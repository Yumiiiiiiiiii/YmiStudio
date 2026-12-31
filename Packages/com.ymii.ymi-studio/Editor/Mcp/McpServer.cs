using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio.Mcp
{
    public sealed class Reply
    {
        public int status = 200;
        public JObject body;      // null なら本文なし
        public readonly Dictionary<string, string> headers = new Dictionary<string, string>();
    }

    /// <summary>
    /// Ymi Studio 専用の MCP サーバー(Streamable HTTP)。このPC(127.0.0.1)からの接続だけを受け付け、
    /// 利用者が開始するまで動かない。2026-07-28 と、initialize を使う旧方式の両方に答える。
    /// 任意のC#やシェルを実行する機能は持たない。
    /// </summary>
    [InitializeOnLoad]
    public static class McpServer
    {
        public const string Modern = "2026-07-28";
        public static readonly string[] Legacy = { "2025-11-25", "2025-06-18" };
        public const int DefaultPort = 27680;
        const int MaxBody = 1 << 20, MaxConcurrent = 4;
        const string RunningKey = "Ymi.Mcp.Running";

        // ---- 設定(プロジェクトごと) ----
        static string projectKey;
        public static string PrefKey(string name)
        {
            if (projectKey == null)
                using (var sha = SHA256.Create())
                    projectKey = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Application.dataPath)), 0, 6).Replace("-", "");
            return "Ymi.Mcp." + projectKey + "." + name;
        }

        public static int Port { get => EditorPrefs.GetInt(PrefKey("port"), DefaultPort); set => EditorPrefs.SetInt(PrefKey("port"), Mathf.Clamp(value, 1024, 65535)); }
        public static bool RequireToken { get => EditorPrefs.GetBool(PrefKey("auth"), true); set { EditorPrefs.SetBool(PrefKey("auth"), value); requireToken = value; } }
        public static Access Level { get => (Access)EditorPrefs.GetInt(PrefKey("access"), (int)Access.Capture); set => EditorPrefs.SetInt(PrefKey("access"), (int)value); }

        public static string Token
        {
            get
            {
                var value = EditorPrefs.GetString(PrefKey("token"), "");
                return value.Length > 0 ? value : NewToken();
            }
        }

        public static string NewToken()
        {
            var bytes = new byte[24];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            var value = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            EditorPrefs.SetString(PrefKey("token"), value);
            token = value;
            return value;
        }

        public static string Url => $"http://127.0.0.1:{(listener != null ? activePort : Port)}/mcp";

        static string version;
        public static string Version => version ?? (version = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(McpServer).Assembly)?.version ?? "dev");

        // 受信スレッドから読む値(EditorPrefs はメインスレッドでしか読めない)
        static volatile string token;
        static volatile bool requireToken = true;
        static int activePort;
        static HttpListener listener;
        static SemaphoreSlim slots;
        public static string LastError { get; private set; }
        public static bool Running => listener != null;

        static McpServer()
        {
            AssemblyReloadEvents.beforeAssemblyReload += () => Shutdown(true);
            EditorApplication.quitting += () => Shutdown(true);
            EditorApplication.update += Pump;
            if (SessionState.GetBool(RunningKey, false)) EditorApplication.delayCall += () => Start();
        }

        public static bool Start()
        {
            if (listener != null) return true;
            LastError = null;
            try
            {
                activePort = Port;
                token = Token;
                requireToken = RequireToken;
                _ = Version;
                var l = new HttpListener();
                l.Prefixes.Add($"http://127.0.0.1:{activePort}/");
                l.Start();
                listener = l;
                slots = new SemaphoreSlim(MaxConcurrent);
                new Thread(() => Accept(l)) { IsBackground = true, Name = "Ymi Studio MCP" }.Start();
                SessionState.SetBool(RunningKey, true);
                Log("server", "start port " + activePort);
                return true;
            }
            catch (Exception e)
            {
                LastError = $"ポート {Port} で開始できません(他のアプリが使っている可能性があります): {e.Message}";
                Log("server", "start failed");
                Debug.LogError("[Ymi Studio MCP] " + LastError);
                return false;
            }
        }

        public static void Stop() { Shutdown(false); SessionState.SetBool(RunningKey, false); }

        static void Shutdown(bool reload)
        {
            // 記録の失敗で受信の停止が飛ばないように、例外はここで止める
            if (reload) try { McpTools.PersistJobs(true); } catch (Exception e) { Debug.LogException(e); }
            if (listener == null) return;
            var l = listener;
            listener = null;
            try { l.Abort(); } catch { }
            while (queue.TryDequeue(out var work)) work.Cancel();
            Log("server", reload ? "stop (reload)" : "stop");
        }

        /// <summary>画面を出さないエディターで動かすとき用(-executeMethod Ymi.PhotoStudio.Mcp.McpServer.StartHeadless)。</summary>
        public static void StartHeadless()
        {
            var port = Environment.GetEnvironmentVariable("YMI_MCP_PORT");
            if (int.TryParse(port, out var p)) Port = p;
            var value = Environment.GetEnvironmentVariable("YMI_MCP_TOKEN");
            if (!string.IsNullOrEmpty(value)) EditorPrefs.SetString(PrefKey("token"), value);
            if (Enum.TryParse(Environment.GetEnvironmentVariable("YMI_MCP_ACCESS"), true, out Access access)) Level = access;
            RequireToken = true;
            if (!Start() && Application.isBatchMode) EditorApplication.Exit(1);
        }

        // ---- 記録 ----
        static readonly ConcurrentQueue<string> history = new ConcurrentQueue<string>();
        static readonly ConcurrentQueue<string> errors = new ConcurrentQueue<string>();
        public static readonly ConcurrentDictionary<string, DateTime> Clients = new ConcurrentDictionary<string, DateTime>();
        static readonly object logLock = new object();
        static string logPath;

        public static string[] History() => history.ToArray();
        public static string[] RecentErrors() => errors.ToArray();

        static string Clean(string s) => new string((s ?? "").Take(80).Select(c => char.IsControl(c) ? ' ' : c).ToArray());

        /// <summary>引数や認証情報は記録しない。</summary>
        static void Log(string client, string what, bool failed = false)
        {
            var line = $"{DateTime.Now:MM-dd HH:mm:ss} {Clean(client)} {what}";
            history.Enqueue(line);
            while (history.Count > 200) history.TryDequeue(out _);
            if (failed)
            {
                errors.Enqueue(line);
                while (errors.Count > 30) errors.TryDequeue(out _);
            }
            if (logPath == null) return;
            lock (logLock)
            {
                try
                {
                    var file = new FileInfo(logPath);
                    if (file.Exists && file.Length > 1 << 20) File.Delete(logPath);
                    Directory.CreateDirectory(Path.GetDirectoryName(logPath));
                    File.AppendAllText(logPath, line + "\n");
                }
                catch (IOException) { }
            }
        }

        // ---- 受信 ----
        static void Accept(HttpListener l)
        {
            while (l.IsListening)
            {
                HttpListenerContext context;
                try { context = l.GetContext(); }
                catch { break; }
                var gate = slots;
                if (!gate.Wait(0))
                {
                    Write(context, new Reply { status = 503, body = Error(null, -32000, "同時接続が多すぎます。") });
                    continue;
                }
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { Write(context, Serve(context)); }
                    catch (Exception e) { Log("server", "request failed: " + e.GetType().Name, true); try { context.Response.Abort(); } catch { } }
                    finally { gate.Release(); }
                });
            }
        }

        const int ReadDeadlineMs = 5000;

        static Reply Serve(HttpListenerContext context)
        {
            var request = context.Request;
            var headers = request.Headers.AllKeys.ToDictionary(k => k, k => request.Headers[k], StringComparer.OrdinalIgnoreCase);
            var denied = Gate(request.HttpMethod, request.Url.AbsolutePath, headers, activePort, requireToken ? token : null);
            // 拒否する場合も本文を読み切ってから返す(読まずに閉じると、応答が届かず切断になることがある)
            var buffer = new MemoryStream();
            var chunk = new byte[8192];
            var total = 0;
            int read;
            // 本文を送り切らない接続が、同時接続の枠を占有し続けないように期限を付ける
            using (new Timer(_ => { try { context.Response.Abort(); } catch { } }, null, ReadDeadlineMs, Timeout.Infinite))
                while (total <= MaxBody * 8 && (read = request.InputStream.Read(chunk, 0, chunk.Length)) > 0)
                {
                    total += read;
                    if (total <= MaxBody && denied == null) buffer.Write(chunk, 0, read);
                }
            if (denied != null) return denied;
            if (total > MaxBody) return new Reply { status = 413, body = Error(null, -32600, "リクエストが大きすぎます。") };
            return Handle(headers, Encoding.UTF8.GetString(buffer.ToArray()), OnMainThread);
        }

        static void Write(HttpListenerContext context, Reply reply)
        {
            try
            {
                var response = context.Response;
                response.StatusCode = reply.status;
                foreach (var h in reply.headers) response.AddHeader(h.Key, h.Value);
                if (reply.body != null)
                {
                    var bytes = Encoding.UTF8.GetBytes(reply.body.ToString(Formatting.None));
                    response.ContentType = "application/json";
                    response.ContentLength64 = bytes.Length;
                    response.OutputStream.Write(bytes, 0, bytes.Length);
                }
                response.Close();
            }
            catch (Exception e) when (e is IOException || e is HttpListenerException || e is ObjectDisposedException) { }
        }

        /// <summary>本文を読む前の確認(Host / Origin / 認証 / パスとメソッド)。</summary>
        public static Reply Gate(string method, string path, IDictionary<string, string> headers, int port, string expectedToken)
        {
            var hosts = new[] { "127.0.0.1:" + port, "localhost:" + port };
            if (!headers.TryGetValue("Host", out var host) || !hosts.Contains(host, StringComparer.OrdinalIgnoreCase))
                return Refuse(403, "Host が許可されていません。");
            if (headers.TryGetValue("Origin", out var origin) && !hosts.Any(h => string.Equals(origin, "http://" + h, StringComparison.OrdinalIgnoreCase)))
                return Refuse(403, "Origin が許可されていません。");
            if (expectedToken != null)
            {
                headers.TryGetValue("Authorization", out var authorization);
                if (!Same(authorization, "Bearer " + expectedToken))
                {
                    var reply = Refuse(401, "認証が必要です。MCP Settings の接続設定を使ってください。");
                    reply.headers["WWW-Authenticate"] = "Bearer";
                    return reply;
                }
            }
            if (path != "/mcp") return Refuse(404, "エンドポイントは /mcp です。");
            if (method != "POST")
            {
                var reply = Refuse(405, "POST だけに対応しています。");
                reply.headers["Allow"] = "POST";
                return reply;
            }
            return null;
        }

        static Reply Refuse(int status, string message)
        {
            Log("?", $"refused {status}", true);
            return new Reply { status = status, body = Error(null, -32600, message) };
        }

        static bool Same(string a, string b)
        {
            if (a == null || a.Length != b.Length) return false;
            var difference = 0;
            for (int i = 0; i < a.Length; i++) difference |= a[i] ^ b[i];
            return difference == 0;
        }

        // ---- メインスレッドでの実行 ----
        sealed class Work
        {
            public Func<object> run;
            public object result;
            public Exception error;
            public readonly ManualResetEventSlim done = new ManualResetEventSlim();
            public int state; // 0=待ち 1=実行中 2=取り消し

            public void Cancel()
            {
                if (Interlocked.CompareExchange(ref state, 2, 0) != 0) return;
                error = new ToolError("interrupted", "Unityの再コンパイルかサーバー停止で中断しました。再接続して状態を確認してください。");
                done.Set();
            }
        }

        static readonly ConcurrentQueue<Work> queue = new ConcurrentQueue<Work>();

        static void Pump()
        {
            logPath = logPath ?? PathGuard.DataRoot + "/mcp/mcp.log";
            // 1回の更新で1件だけ(エディターを固めないため)
            while (queue.TryDequeue(out var work))
            {
                if (Interlocked.CompareExchange(ref work.state, 1, 0) != 0) continue;
                try { work.result = work.run(); }
                catch (Exception e) { work.error = e; }
                work.done.Set();
                break;
            }
        }

        static object OnMainThread(Func<object> run)
        {
            var work = new Work { run = run };
            queue.Enqueue(work);
            if (!work.done.Wait(TimeSpan.FromSeconds(45)))
            {
                // 始まっていなければ取り消す(後から勝手に実行されないように)
                if (Interlocked.CompareExchange(ref work.state, 2, 0) == 0)
                    throw new ToolError("editor_busy", "Unityが応答していません(コンパイル中やダイアログ表示中かもしれません)。操作は実行していません。");
                if (!work.done.Wait(TimeSpan.FromMinutes(5))) throw new ToolError("timeout", "時間内に終わりませんでした。studio_get_status で状態を確認してください。");
            }
            if (work.error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(work.error).Throw();
            return work.result;
        }

        // ---- JSON-RPC ----
        sealed class RpcError : Exception
        {
            public readonly int code, status;
            public readonly JObject data;
            public RpcError(int code, string message, int status = 200, JObject data = null) : base(message) { this.code = code; this.status = status; this.data = data; }
        }

        static JObject Error(JToken id, int code, string message, JObject data = null)
        {
            var error = new JObject { ["code"] = code, ["message"] = message };
            if (data != null) error["data"] = data;
            return new JObject { ["jsonrpc"] = "2.0", ["id"] = id ?? JValue.CreateNull(), ["error"] = error };
        }

        const string Instructions = "Ymi Studio(VRChatアバターの撮影・動画・MMD)を操作します。最初に studio_get_status を呼び、アバターが無ければ avatar_list → avatar_add。" +
            "見た目を変えたら capture_preview で確認してください。時間のかかる出力は render_start の jobId を render_get_status で追います。";

        /// <summary>JSON-RPC 1件を処理する。invoke はメインスレッドで実行する手段。</summary>
        public static Reply Handle(IDictionary<string, string> headers, string body, Func<Func<object>, object> invoke)
        {
            JObject message;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(body)) { MaxDepth = 32, DateParseHandling = DateParseHandling.None })
                    message = JObject.Load(reader);
            }
            catch (JsonException) { return new Reply { status = 400, body = Error(null, -32700, "JSONとして読めないか、対応していない形式です(バッチは不可)。") }; }

            var id = message["id"];
            var method = message["method"]?.Type == JTokenType.String ? (string)message["method"] : null;
            if (method == null || id == null) return new Reply { status = 202 };
            if (id.Type != JTokenType.String && id.Type != JTokenType.Integer) return new Reply { status = 400, body = Error(null, -32600, "id が不正です。") };

            var parameters = message["params"] as JObject ?? new JObject();
            var meta = parameters["_meta"] as JObject;
            var requested = meta?["io.modelcontextprotocol/protocolVersion"]?.ToString();
            headers.TryGetValue("MCP-Protocol-Version", out var headerVersion);
            var modern = requested != null || headerVersion == Modern || method == "server/discover";
            var client = meta?["io.modelcontextprotocol/clientInfo"]?["name"]?.ToString()
                ?? parameters["clientInfo"]?["name"]?.ToString()
                ?? (headers.TryGetValue("User-Agent", out var agent) ? agent : "unknown");
            client = Clean(client);
            if (Clients.Count < 50 || Clients.ContainsKey(client)) Clients[client] = DateTime.Now;

            try
            {
                if (modern) CheckModern(headers, method, parameters, meta, requested, headerVersion);
                else if (method != "initialize" && headerVersion != null && !Legacy.Contains(headerVersion)) throw Unsupported(headerVersion);
                var result = Dispatch(method, parameters, modern, client, invoke);
                if (modern)
                {
                    result["resultType"] = "complete";
                    result["_meta"] = new JObject { ["io.modelcontextprotocol/serverInfo"] = ServerInfo() };
                }
                return new Reply { body = new JObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result } };
            }
            catch (RpcError e)
            {
                Log(client, $"{Clean(method)} error {e.code}", true);
                return new Reply { status = e.status, body = Error(id, e.code, e.Message, e.data) };
            }
            catch (ToolError e)
            {
                Log(client, $"{Clean(method)} {e.Code}", true);
                return new Reply { body = Error(id, -32603, e.Message, new JObject { ["code"] = e.Code }) };
            }
            catch (Exception e)
            {
                Log(client, $"{Clean(method)} {e.GetType().Name}", true);
                Debug.LogException(e);
                return new Reply { body = Error(id, -32603, "内部エラーです。Unityのコンソールを確認してください。") };
            }
        }

        static JObject ServerInfo() => new JObject { ["name"] = "ymi-studio", ["title"] = "Ymi Studio MCP", ["version"] = Version };
        static JObject Capabilities() => new JObject { ["tools"] = new JObject(), ["resources"] = new JObject(), ["prompts"] = new JObject() };

        static RpcError Unsupported(string requested) => new RpcError(-32022, "Unsupported protocol version", 400,
            new JObject { ["supported"] = new JArray(new[] { Modern }.Concat(Legacy)), ["requested"] = requested });

        static void CheckModern(IDictionary<string, string> headers, string method, JObject parameters, JObject meta, string requested, string headerVersion)
        {
            if (requested == null || meta["io.modelcontextprotocol/clientCapabilities"] == null)
                throw new RpcError(-32602, "_meta の protocolVersion と clientCapabilities が必要です。", 400);
            if (requested != Modern) throw Unsupported(requested);
            var name = method == "tools/call" || method == "prompts/get" ? (string)parameters["name"] : method == "resources/read" ? (string)parameters["uri"] : null;
            headers.TryGetValue("Mcp-Method", out var headerMethod);
            headers.TryGetValue("Mcp-Name", out var headerName);
            if (headerName != null && headerName.StartsWith("=?base64?") && headerName.EndsWith("?="))
            {
                try { headerName = Encoding.UTF8.GetString(Convert.FromBase64String(headerName.Substring(9, headerName.Length - 11))); }
                catch (FormatException) { headerName = null; }
            }
            if (headerVersion != requested || headerMethod != method || name != null && headerName != name)
                throw new RpcError(-32020, "ヘッダーと本文が一致しません。", 400);
        }

        static JObject Cached(JObject result, bool modern, int ttl)
        {
            if (modern) { result["ttlMs"] = ttl; result["cacheScope"] = "private"; }
            return result;
        }

        static JObject Dispatch(string method, JObject p, bool modern, string client, Func<Func<object>, object> invoke)
        {
            switch (method)
            {
                case "server/discover":
                    return Cached(new JObject { ["supportedVersions"] = new JArray(new[] { Modern }.Concat(Legacy)), ["capabilities"] = Capabilities(), ["instructions"] = Instructions }, true, 60000);
                case "initialize" when !modern:
                    var wanted = (string)p["protocolVersion"];
                    Log(client, "initialize " + Clean(wanted));
                    return new JObject { ["protocolVersion"] = Legacy.Contains(wanted) ? wanted : Legacy[0], ["capabilities"] = Capabilities(), ["serverInfo"] = ServerInfo(), ["instructions"] = Instructions };
                case "ping" when !modern: return new JObject();
                case "tools/list": return Cached(new JObject { ["tools"] = new JArray((JArray)invoke(() => McpCalls.ToolList())) }, modern, 60000);
                case "tools/call":
                {
                    var name = (string)p["name"];
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var result = (JObject)invoke(() => McpCalls.Call(name, p["arguments"] as JObject ?? new JObject()));
                    if (result == null) throw new RpcError(-32602, "そのツールはありません: " + Clean(name));
                    var failed = (bool?)result["isError"] == true;
                    Log(client, $"{Clean(name)} {(failed ? (string)result["structuredContent"]?["code"] : "ok")} {watch.ElapsedMilliseconds}ms", failed);
                    return result;
                }
                case "resources/list": return Cached(new JObject { ["resources"] = McpCalls.ResourceList() }, modern, 60000);
                case "resources/templates/list": return Cached(new JObject { ["resourceTemplates"] = McpCalls.ResourceTemplates() }, modern, 60000);
                case "resources/read":
                {
                    var uri = (string)p["uri"] ?? "";
                    var data = (JToken)invoke(() => McpCalls.ReadResource(uri));
                    if (data == null) throw new RpcError(modern ? -32602 : -32002, "そのリソースはありません: " + Clean(uri));
                    Log(client, "read " + Clean(uri));
                    return Cached(new JObject { ["contents"] = new JArray(new JObject { ["uri"] = uri, ["mimeType"] = "application/json", ["text"] = data.ToString(Formatting.None) }) }, modern, 0);
                }
                case "prompts/list": return Cached(new JObject { ["prompts"] = McpCalls.PromptList() }, modern, 60000);
                case "prompts/get":
                    return McpCalls.GetPrompt((string)p["name"], p["arguments"] as JObject) ?? throw new RpcError(-32602, "そのプロンプトはありません。");
                default: throw new RpcError(-32601, "Method not found", modern ? 404 : 200);
            }
        }
    }
}

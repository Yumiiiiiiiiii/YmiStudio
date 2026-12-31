using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio.Mcp
{
    /// <summary>MCPサーバーの開始・停止と、接続の設定。利用者の設定ファイルは書き換えない(コピーするだけ)。</summary>
    public sealed class McpSettingsWindow : EditorWindow
    {
        Vector2 scroll;
        int client;
        string testResult = "";
        bool showToken;

        static readonly string[] ClientNames = { "Claude Code", "Codex", "Antigravity", "Cursor" };
        static readonly string[] AccessNames = { "読み取り専用", "撮影操作(標準)", "編集操作" };

        [MenuItem("Tools/Ymi Studio/MCP Settings", false, 40)]
        public static void Open() => GetWindow<McpSettingsWindow>("Ymi Studio MCP").minSize = new Vector2(460, 420);

        /// <summary>トークンは設定ファイルに直接書かず、環境変数で渡す形を基本にする。</summary>
        public static string Config(int index, string url)
        {
            switch (index)
            {
                case 0: return "# .mcp.json(プロジェクト直下)に追記\n" + new JObject { ["mcpServers"] = new JObject { ["ymi-studio"] = new JObject {
                    ["type"] = "http", ["url"] = url, ["headers"] = new JObject { ["Authorization"] = "Bearer ${YMI_MCP_TOKEN}" } } } };
                case 1: return "# ~/.codex/config.toml に追記\n[mcp_servers.ymi-studio]\nurl = \"" + url + "\"\nbearer_token_env_var = \"YMI_MCP_TOKEN\"\ntool_timeout_sec = 360\n";
                case 2: return "# ~/.gemini/config/mcp_config.json か .agents/mcp_config.json の mcpServers に追記\n# Antigravity は環境変数を展開しないため、<TOKEN> をトークンに置き換える。このファイルは共有・コミットしない\n" +
                    new JObject { ["mcpServers"] = new JObject { ["ymi-studio"] = new JObject { ["serverUrl"] = url, ["headers"] = new JObject { ["Authorization"] = "Bearer <TOKEN>" } } } };
                default: return "# ~/.cursor/mcp.json か .cursor/mcp.json の mcpServers に追記\n" +
                    new JObject { ["mcpServers"] = new JObject { ["ymi-studio"] = new JObject { ["url"] = url, ["headers"] = new JObject { ["Authorization"] = "Bearer ${env:YMI_MCP_TOKEN}" } } } };
            }
        }

        void OnInspectorUpdate() => Repaint();

        void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.HelpBox(McpServer.Running ? "動作中: " + McpServer.Url : "停止中。開始するまで接続は受け付けません。", McpServer.Running ? MessageType.Info : MessageType.None);
            if (McpServer.LastError != null) EditorGUILayout.HelpBox(McpServer.LastError, MessageType.Error);

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(McpServer.Running)) if (GUILayout.Button("開始")) McpServer.Start();
                using (new EditorGUI.DisabledScope(!McpServer.Running))
                {
                    if (GUILayout.Button("停止")) McpServer.Stop();
                    if (GUILayout.Button("再起動")) { McpServer.Stop(); McpServer.Start(); }
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("接続", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("方式", "Streamable HTTP(このPCのみ / 127.0.0.1)");
            using (new EditorGUI.DisabledScope(McpServer.Running)) McpServer.Port = EditorGUILayout.DelayedIntField("ポート", McpServer.Port);
            McpServer.Level = (Access)EditorGUILayout.Popup("権限", (int)McpServer.Level, AccessNames);
            EditorGUILayout.HelpBox(McpServer.Level == Access.Read ? "状態を読むだけです。" : McpServer.Level == Access.Capture
                ? "撮影画面の操作と撮影・出力ができます。シーンや保存データは変えません。" : "アバターの追加(マネキン作成を含む)、セットの保存・読み込み、対応表の保存もできます。", MessageType.None);
            var require = EditorGUILayout.Toggle("トークン認証(推奨)", McpServer.RequireToken);
            if (require != McpServer.RequireToken && (require || EditorUtility.DisplayDialog("Ymi Studio MCP", "認証を切ると、このPCのどのプログラムからでも操作できます。切りますか。", "切る", "やめる")))
            {
                McpServer.RequireToken = require;
                if (McpServer.Running) { McpServer.Stop(); McpServer.Start(); }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("トークン", showToken ? McpServer.Token : "••••••••", EditorStyles.textField);
                showToken = GUILayout.Toggle(showToken, "表示", GUI.skin.button, GUILayout.Width(48));
                if (GUILayout.Button("コピー", GUILayout.Width(56))) EditorGUIUtility.systemCopyBuffer = McpServer.Token;
                if (GUILayout.Button("作り直す", GUILayout.Width(64))) McpServer.NewToken();
            }
            if (GUILayout.Button("環境変数を設定するコマンドをコピー(PowerShell・この窓だけ)"))
                EditorGUIUtility.systemCopyBuffer = "$env:YMI_MCP_TOKEN = '" + McpServer.Token + "'";

            using (new EditorGUI.DisabledScope(!McpServer.Running))
                if (GUILayout.Button("接続テスト")) Test();
            if (testResult.Length > 0) EditorGUILayout.LabelField(testResult, EditorStyles.wordWrappedLabel);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("読み込みを許可するフォルダ(モーションや音声の置き場)", EditorStyles.boldLabel);
            var folders = PathGuard.ImportFolders;
            for (int i = 0; i < folders.Count; i++)
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(folders[i]);
                    if (GUILayout.Button("削除", GUILayout.Width(48))) { folders.RemoveAt(i); PathGuard.ImportFolders = folders; break; }
                }
            if (GUILayout.Button("フォルダを追加"))
            {
                var picked = EditorUtility.OpenFolderPanel("読み込みを許可するフォルダ", "", "");
                if (!string.IsNullOrEmpty(picked) && System.IO.Path.GetDirectoryName(picked) != null) PathGuard.ImportFolders = folders.Append(picked).Distinct().ToList();
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("クライアントの設定例", EditorStyles.boldLabel);
            client = GUILayout.Toolbar(client, ClientNames);
            var config = Config(client, McpServer.Url);
            EditorGUILayout.TextArea(config);
            if (GUILayout.Button("この設定例をコピー(既存の設定は消さず、項目を追記してください)")) EditorGUIUtility.systemCopyBuffer = config;

            if (GUILayout.Button("Skillをこのプロジェクトにコピー(.claude / .agents、上書きしない)")) testResult = InstallSkills(PathGuard.ProjectRoot);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("接続してきたクライアント", EditorStyles.boldLabel);
            foreach (var pair in McpServer.Clients.ToArray()) EditorGUILayout.LabelField(pair.Key, pair.Value.ToString("HH:mm:ss"));
            EditorGUILayout.LabelField("実行中の出力", RenderQueue.Busy ? "あり" : "なし");
            EditorGUILayout.LabelField("操作の履歴(新しい順)", EditorStyles.boldLabel);
            foreach (var line in McpServer.History().Reverse().Take(25)) EditorGUILayout.LabelField(line);
            EditorGUILayout.LabelField("失敗の履歴", EditorStyles.boldLabel);
            foreach (var line in McpServer.RecentErrors().Reverse().Take(10)) EditorGUILayout.LabelField(line);
            EditorGUILayout.EndScrollView();
        }

        /// <summary>同梱のSkillをプロジェクトに置く。既にあるファイルは変えない。</summary>
        public static string InstallSkills(string projectRoot)
        {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(McpSettingsWindow).Assembly);
            if (package == null) return "パッケージの場所が分かりません。";
            var source = System.IO.Path.Combine(package.resolvedPath, "Clients~", "skills");
            int copied = 0, kept = 0;
            foreach (var folder in System.IO.Directory.GetDirectories(source))
                foreach (var target in new[] { ".claude", ".agents" })
                {
                    var file = System.IO.Path.Combine(projectRoot, target, "skills", System.IO.Path.GetFileName(folder), "SKILL.md");
                    if (System.IO.File.Exists(file)) { kept++; continue; }
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
                    System.IO.File.Copy(System.IO.Path.Combine(folder, "SKILL.md"), file);
                    copied++;
                }
            return $"Skillを{copied}件コピーしました(既存の{kept}件は変えていません)。";
        }

        void Test()
        {
            var url = McpServer.Url;
            var bearer = McpServer.RequireToken ? McpServer.Token : null;
            testResult = "確認中…";
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    var web = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
                    web.Method = "POST"; web.ContentType = "application/json"; web.Timeout = 5000; web.Proxy = null;
                    if (bearer != null) web.Headers["Authorization"] = "Bearer " + bearer;
                    var body = System.Text.Encoding.UTF8.GetBytes("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-11-25\",\"capabilities\":{},\"clientInfo\":{\"name\":\"settings-test\",\"version\":\"1\"}}}");
                    using (var s = web.GetRequestStream()) s.Write(body, 0, body.Length);
                    using (var response = (System.Net.HttpWebResponse)web.GetResponse()) testResult = "接続できました(HTTP " + (int)response.StatusCode + ")";
                }
                catch (Exception e) { testResult = "接続できません: " + e.Message; }
            });
        }
    }
}

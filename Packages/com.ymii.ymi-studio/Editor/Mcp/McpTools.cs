using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Ymi.PhotoStudio.Mmd;

namespace Ymi.PhotoStudio.Mcp
{
    /// <summary>ツールの定義と実装。すべてメインスレッドで呼ぶ。</summary>
    public static partial class McpTools
    {
        static List<Tool> all;
        public static List<Tool> All => all ?? (all = Build().Concat(MotionTools()).ToList());

        // ---- 引数の短い書き方 ----
        static Param S(string name, string description, bool required = false, params string[] options) =>
            new Param { name = name, description = description, required = required, options = options.Length > 0 ? options : null };
        static Param N(string name, string description, double? min = null, double? max = null, bool required = false) =>
            new Param { name = name, type = "number", description = description, min = min, max = max, required = required };
        static Param I(string name, string description, double? min = null, double? max = null, bool required = false) =>
            new Param { name = name, type = "integer", description = description, min = min, max = max, required = required };
        static Param B(string name, string description) => new Param { name = name, type = "boolean", description = description };
        static Param Strings(string name, string description, bool required = false) => new Param { name = name, type = "strings", description = description, required = required };
        static Param V(string name, string description) => new Param { name = name, type = "array", description = description };
        static readonly Param Actor = I("actor", "アバターの番号(0=1人目, 1=2人目)。既定 0", 0, 1);

        static Tool T(string name, Access access, string description, Func<Args, ToolResult> run, params Param[] parameters) =>
            new Tool { name = name, access = access, description = description, run = run, parameters = parameters };

        static Tool Destructive(this Tool t) { t.destructive = true; return t; }

        // ---- 共通 ----
        static StudioWindow Window => StudioWindow.Instance();

        static ShotState State => Window.Session.State;

        static ActorState ActorOf(Args a)
        {
            var i = a.Int("actor");
            var w = Window;
            if (i >= w.ApiAvatars.Count || w.ApiAvatars[i] == null) throw new ToolError("avatar_not_found", $"アバター {i} が選択されていません。先に avatar_add を呼んでください。");
            return w.Session.State.actors[i];
        }

        static AvatarRig RigOf(Args a)
        {
            ActorOf(a);
            var w = Window;
            w.ApiEnsureRig();
            var i = a.Int("actor");
            if (i >= w.Session.Rigs.Count) throw new ToolError("avatar_unavailable", "アバターを準備できませんでした。studio_get_errors を確認してください。");
            return w.Session.Rigs[i];
        }

        static void Edit(string key, Action change)
        {
            var w = Window;
            w.Edit("mcp-" + key, change);
            w.ApiRefresh();
        }

        static JObject Page<T>(Args a, IEnumerable<T> source, Func<T, object> map)
        {
            var list = source.ToList();
            var offset = a.Int("offset");
            var limit = a.Int("limit", 50);
            return JObject.FromObject(new
            {
                total = list.Count,
                offset,
                nextOffset = offset + limit < list.Count ? (int?)(offset + limit) : null,
                items = list.Skip(offset).Take(limit).Select(map).ToArray(),
            });
        }

        static ToolResult Listed<T>(Args a, IEnumerable<T> source, Func<T, string> text, Func<T, object> map)
        {
            var query = a.Str("query");
            if (!string.IsNullOrEmpty(query)) source = source.Where(x => text(x).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
            return new ToolResult { data = Page(a, source, map) };
        }

        static readonly Param[] Paging = { S("query", "名前やIDの部分一致"), I("offset", "開始位置", 0, 100000), I("limit", "件数(既定50)", 1, 200) };

        static float[] A3(Vector3 v) => new[] { Mathf.Round(v.x * 1000) / 1000, Mathf.Round(v.y * 1000) / 1000, Mathf.Round(v.z * 1000) / 1000 };

        public static JObject Status()
        {
            var w = StudioWindow.Instance(false);
            var state = w != null ? w.Session.State : null;
            return JObject.FromObject(new
            {
                package = "com.ymii.ymi-studio",
                version = McpServer.Version,
                unity = Application.unityVersion,
                project = Path.GetFileName(PathGuard.ProjectRoot),
                playMode = EditorApplication.isPlaying,
                compiling = EditorApplication.isCompiling,
                studioOpen = w != null,
                access = McpServer.Level.ToString().ToLowerInvariant(),
                rendering = RenderQueue.Busy,
                avatars = w == null ? new object[0] : w.ApiAvatars.Where(x => x != null).Select((x, i) => (object)new
                {
                    actor = i, name = x.name, pose = state.actors[i].poseId, expression = state.actors[i].expressionId,
                    position = A3(state.actors[i].position), yaw = state.actors[i].yaw,
                    // null でなければ、指定した元モデルを読めず標準の骨格で再生している
                    mmdModelError = state.actors[i].mmd == null ? null : Mmd.MmdLibrary.ModelError(state.actors[i].mmd),
                }).ToArray(),
                camera = state == null ? null : new
                {
                    state.camera.framing, state.camera.focalLength, state.camera.free, state.camera.yaw, state.camera.pitch, state.camera.zoom,
                    position = A3(state.camera.position), euler = A3(state.camera.euler),
                },
                background = state?.background.id,
                lighting = state?.lighting.id,
            });
        }

        // ---- 撮影 ----

        static (int width, int height) Size(Args a, int fallback, int limit)
        {
            var width = a.Int("width", fallback);
            var export = Window.ApiExport;
            var height = a.Int("height", Mathf.Clamp(Mathf.RoundToInt(width * export.height / (float)export.width), 64, limit));
            return (width, height);
        }

        static byte[] Encode(Texture2D texture, bool transparent, int quality, out string mime)
        {
            mime = transparent ? "image/png" : "image/jpeg";
            var bytes = transparent ? texture.EncodeToPNG() : texture.EncodeToJPG(quality);
            UnityEngine.Object.DestroyImmediate(texture);
            return bytes;
        }

        static ToolResult Preview(Args a)
        {
            if (Window.ApiAvatars.All(x => x == null)) throw new ToolError("avatar_not_found", "アバターがありません。先に avatar_add を呼んでください。");
            var (width, height) = Size(a, 576, 1600);
            var transparent = a.Flag("transparent");
            var texture = Window.ApiCapture(width, height, transparent ? CaptureMode.Transparent : CaptureMode.Full);
            var region = a.Str("region", "all");
            if (region == "face")
            {
                var rig = Window.Session.Rigs[Mathf.Min(a.Int("actor"), Window.Session.Rigs.Count - 1)];
                var head = rig.Bone(HumanBodyBones.Head).position + Vector3.up * rig.HeadUnit * 0.4f;
                var camera = Window.Session.Camera;
                var center = camera.WorldToViewportPoint(head);
                var edge = camera.WorldToViewportPoint(head + camera.transform.up * rig.HeadUnit * 1.1f);
                var half = Mathf.Max(32, (int)(Mathf.Abs(edge.y - center.y) * height));
                var x = Mathf.Clamp((int)(center.x * width) - half, 0, width - 1);
                var y = Mathf.Clamp((int)(center.y * height) - half, 0, height - 1);
                int w = Mathf.Min(half * 2, width - x), h = Mathf.Min(half * 2, height - y);
                var crop = new Texture2D(w, h, TextureFormat.RGBA32, false);
                crop.SetPixels(texture.GetPixels(x, y, w, h));
                UnityEngine.Object.DestroyImmediate(texture);
                texture = crop;
                width = w; height = h;
            }
            var result = ToolResult.Of(new { width, height, region, transparent });
            result.image = Encode(texture, transparent, a.Int("quality", 80), out result.mime);
            return result;
        }

        static ToolResult Photo(Args a)
        {
            if (Window.ApiAvatars.All(x => x == null)) throw new ToolError("avatar_not_found", "アバターがありません。");
            var export = Window.ApiExport;
            var width = a.Int("width", export.width);
            var height = a.Int("height", export.height);
            var mode = a.Flag("transparent") ? CaptureMode.Transparent : CaptureMode.Full;
            var folder = PathGuard.ProjectRoot + "/YmiPhotos/mcp";
            Directory.CreateDirectory(folder);
            var name = PathGuard.Name(a.Str("name"), "photo_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            var path = RenderJob.FreePath(folder, name, ".png").Replace('\\', '/');
            Window.ApiSave(path, width, height, mode);
            return ToolResult.Of(new { path, width, height, bytes = new FileInfo(path).Length });
        }

        // ---- レンダリングのジョブ ----

        static readonly ConditionalWeakTable<RenderJob, string> jobIds = new ConditionalWeakTable<RenderJob, string>();
        static string JobFile => PathGuard.DataRoot + "/mcp/jobs.json";

        static string IdOf(RenderJob job) => jobIds.GetValue(job, _ => "r" + Guid.NewGuid().ToString("N").Substring(0, 8));

        static JObject Describe(RenderJob j) => JObject.FromObject(new
        {
            jobId = IdOf(j), state = j.State.ToString().ToLowerInvariant(), frame = j.Frame, total = j.Total,
            progress = j.Total > 0 ? Math.Round(j.Frame / (double)j.Total, 3) : 0,
            remainingSeconds = j.Remaining >= 0 ? Math.Round(j.Remaining, 1) : (double?)null,
            output = j.output, verification = j.Verification,
        });

        /// <summary>再コンパイル後も状態を答えられるように、ジョブの一覧を書き出す。</summary>
        public static void PersistJobs(bool interrupted)
        {
            if (RenderQueue.Jobs.Count == 0) return;
            var saved = SavedJobs();
            foreach (var j in RenderQueue.Jobs)
            {
                var d = Describe(j);
                if (interrupted && (j.State == JobState.Running || j.State == JobState.Waiting || j.State == JobState.Paused)) d["state"] = "interrupted";
                saved.Children<JObject>().FirstOrDefault(x => (string)x["jobId"] == (string)d["jobId"])?.Remove();
                saved.Add(d);
            }
            while (saved.Count > 30) saved.RemoveAt(0);
            Directory.CreateDirectory(Path.GetDirectoryName(JobFile));
            File.WriteAllText(JobFile, saved.ToString());
        }

        static JArray SavedJobs()
        {
            try { return File.Exists(JobFile) ? JArray.Parse(File.ReadAllText(JobFile)) : new JArray(); }
            catch { return new JArray(); }
        }

        static RenderJob JobOf(string id) => RenderQueue.Jobs.FirstOrDefault(j => IdOf(j) == id);

        public static JArray Jobs()
        {
            var list = new JArray(RenderQueue.Jobs.Select(Describe));
            foreach (var old in SavedJobs().Children<JObject>())
                if (list.All(x => (string)x["jobId"] != (string)old["jobId"])) list.Add(old);
            return list;
        }

        static ToolResult Status(Args a)
        {
            var id = a.Str("jobId");
            if (id == null) return new ToolResult { data = new JObject { ["jobs"] = Jobs() } };
            var found = Jobs().Children<JObject>().FirstOrDefault(x => (string)x["jobId"] == id);
            if (found == null) throw new ToolError("job_not_found", "そのジョブはありません: " + id);
            var job = JobOf(id);
            if (job != null && a.Flag("log")) found["log"] = new JArray(job.Log.Skip(Mathf.Max(0, job.Log.Count - 30)));
            return new ToolResult { data = found };
        }
    }
}

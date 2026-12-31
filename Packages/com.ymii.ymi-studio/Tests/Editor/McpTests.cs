using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Ymi.PhotoStudio.Mcp;

namespace Ymi.PhotoStudio.Tests
{
    public class McpTests
    {
        const string Token = "test-token";
        Access previous;

        [SetUp] public void Before() { previous = McpServer.Level; McpServer.Level = Access.Capture; }
        [TearDown] public void After() => McpServer.Level = previous;

        static Dictionary<string, string> Headers(params (string, string)[] extra)
        {
            var h = new Dictionary<string, string> { ["Host"] = "127.0.0.1:27680", ["Authorization"] = "Bearer " + Token };
            foreach (var (k, v) in extra) h[k] = v;
            return h;
        }

        static Reply Legacy(string method, JObject parameters = null, string id = "1") =>
            McpServer.Handle(new Dictionary<string, string>(), new JObject { ["jsonrpc"] = "2.0", ["id"] = int.Parse(id), ["method"] = method, ["params"] = parameters ?? new JObject() }.ToString(), f => f());

        static Reply Modern(string method, JObject parameters = null, string name = null, string version = McpServer.Modern)
        {
            var p = parameters ?? new JObject();
            p["_meta"] = new JObject { ["io.modelcontextprotocol/protocolVersion"] = version, ["io.modelcontextprotocol/clientCapabilities"] = new JObject() };
            var h = new Dictionary<string, string> { ["MCP-Protocol-Version"] = version, ["Mcp-Method"] = method };
            if (name != null) h["Mcp-Name"] = name;
            return McpServer.Handle(h, new JObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = method, ["params"] = p }.ToString(), f => f());
        }

        static JObject Call(string tool, object arguments = null) =>
            (JObject)Legacy("tools/call", new JObject { ["name"] = tool, ["arguments"] = arguments == null ? new JObject() : JObject.FromObject(arguments) }).body["result"];

        static JObject Ok(string tool, object arguments = null)
        {
            var result = Call(tool, arguments);
            Assert.IsFalse((bool)result["isError"], tool + ": " + result["structuredContent"]);
            return (JObject)result["structuredContent"];
        }

        static string Code(string tool, object arguments = null)
        {
            var result = Call(tool, arguments);
            Assert.IsTrue((bool)result["isError"], tool + " が成功してしまった");
            return (string)result["structuredContent"]["code"];
        }

        static float[] Depth(StudioSession studio)
        {
            var target = RenderTexture.GetTemporary(160, 200, 0, RenderTextureFormat.RFloat);
            var cb = new UnityEngine.Rendering.CommandBuffer();
            cb.SetRenderTarget(target);
            cb.ClearRenderTarget(false, true, new Color(1000, 0, 0, 0));
            typeof(StudioSession).GetMethod("DrawActorDepth", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(studio, new object[] { cb, target });
            Graphics.ExecuteCommandBuffer(cb);
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var texture = new Texture2D(160, 200, TextureFormat.RFloat, false);
            texture.ReadPixels(new Rect(0, 0, 160, 200), 0, 0);
            var values = texture.GetPixels().Select(c => c.r).ToArray();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(texture);
            cb.Dispose();
            return values;
        }

        static int Changed(float[] a, float[] b) => Enumerable.Range(0, a.Length).Count(i => Mathf.Abs(a[i] - b[i]) > 0.001f);

        [Test]
        public void GateRejectsWrongHostOriginTokenAndMethod()
        {
            Assert.IsNull(McpServer.Gate("POST", "/mcp", Headers(), 27680, Token));
            Assert.AreEqual(403, McpServer.Gate("POST", "/mcp", Headers(("Host", "evil.example:27680")), 27680, Token).status);
            Assert.AreEqual(403, McpServer.Gate("POST", "/mcp", Headers(("Origin", "http://evil.example")), 27680, Token).status);
            Assert.IsNull(McpServer.Gate("POST", "/mcp", Headers(("Origin", "http://localhost:27680")), 27680, Token));
            Assert.AreEqual(401, McpServer.Gate("POST", "/mcp", Headers(("Authorization", "Bearer wrong")), 27680, Token).status);
            Assert.AreEqual(405, McpServer.Gate("GET", "/mcp", Headers(), 27680, Token).status);
            Assert.AreEqual(404, McpServer.Gate("POST", "/other", Headers(), 27680, Token).status);
        }

        [Test]
        public void LegacyHandshakeAndNotifications()
        {
            var init = Legacy("initialize", new JObject { ["protocolVersion"] = "2025-06-18" }).body["result"];
            Assert.AreEqual("2025-06-18", (string)init["protocolVersion"]);
            Assert.AreEqual("ymi-studio", (string)init["serverInfo"]["name"]);
            Assert.AreEqual("2025-11-25", (string)Legacy("initialize", new JObject { ["protocolVersion"] = "2024-11-05" }).body["result"]["protocolVersion"]);
            Assert.AreEqual(202, McpServer.Handle(new Dictionary<string, string>(), "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}", f => f()).status);
            Assert.AreEqual(-32601, (int)Legacy("nope").body["error"]["code"]);
            Assert.AreEqual(-32700, (int)McpServer.Handle(new Dictionary<string, string>(), "[]", f => f()).body["error"]["code"]);
        }

        [Test]
        public void ModernRequestsAreValidated()
        {
            var discover = Modern("server/discover").body["result"];
            Assert.AreEqual("complete", (string)discover["resultType"]);
            CollectionAssert.Contains(discover["supportedVersions"].Select(x => (string)x).ToList(), McpServer.Modern);
            Assert.IsNotNull(discover["ttlMs"]);
            var unsupported = Modern("tools/list", version: "1900-01-01");
            Assert.AreEqual(400, unsupported.status);
            Assert.AreEqual(-32022, (int)unsupported.body["error"]["code"]);
            var mismatch = Modern("tools/call", new JObject { ["name"] = "studio_get_status" }, "other_tool");
            Assert.AreEqual(-32020, (int)mismatch.body["error"]["code"]);
            Assert.AreEqual(404, Modern("ping").status);
            var call = Modern("tools/call", new JObject { ["name"] = "studio_get_status" }, "studio_get_status").body["result"];
            Assert.AreEqual("complete", (string)call["resultType"]);
            Assert.IsFalse((bool)call["isError"]);
        }

        [Test]
        public void EveryToolHasSchemaAndNoCodeExecution()
        {
            var tools = (JArray)Legacy("tools/list").body["result"]["tools"];
            var names = tools.Select(t => (string)t["name"]).ToList();
            Assert.AreEqual(names.Count, names.Distinct().Count());
            foreach (var tool in tools)
            {
                Assert.IsNotEmpty((string)tool["description"], (string)tool["name"]);
                Assert.LessOrEqual(((string)tool["description"]).Length, 2000);
                Assert.AreEqual("object", (string)tool["inputSchema"]["type"]);
                Assert.IsNotNull(tool["annotations"]["readOnlyHint"]);
            }
            Assert.IsFalse(names.Any(n => n.Contains("execute") || n.Contains("shell") || n.Contains("eval")));
        }

        [Test]
        public void ArgumentsPermissionsAndPathsAreChecked()
        {
            Assert.AreEqual(-32602, (int)Legacy("tools/call", new JObject { ["name"] = "no_such_tool" }).body["error"]["code"]);
            Assert.AreEqual("invalid_argument", Code("camera_apply_preset"));
            Assert.AreEqual("invalid_argument", Code("studio_get_status", new { extra = 1 }));
            Assert.AreEqual("invalid_argument", Code("camera_set", new { position = new[] { 1, 2 } }));
            Assert.AreEqual("out_of_range", Code("camera_set", new { focalLength = 100000 }));
            McpServer.Level = Access.Read;
            Assert.AreEqual("forbidden", Code("camera_set", new { zoom = 1 }));
            McpServer.Level = Access.Capture;
            Assert.AreEqual("forbidden", Code("avatar_add", new { mannequin = true }));
            McpServer.Level = Access.Edit;
            Assert.AreEqual("confirmation_required", Code("studio_load_project", new { name = "x" }));
            Assert.AreEqual("path_not_allowed", Code("studio_load_project", new { name = "../../x", confirm = true }));
            Assert.AreEqual("path_not_allowed", Code("mmd_inspect", new { path = "C:/Windows/win.ini" }));
            Assert.AreEqual("path_not_allowed", Code("mmd_inspect", new { path = "../../outside.vmd" }));
            Assert.AreEqual("path_not_allowed", Code("mmd_inspect", new { path = @"\\server\share\a.vmd" }));
            Assert.AreEqual("file_not_found", Code("mmd_inspect", new { path = "missing.vmd" }));
            Assert.Throws<ToolError>(() => PathGuard.CheckEmbedded(JObject.Parse("{\"state\":{\"imagePath\":\"C:/Windows/a.png\"}}")));
            Assert.DoesNotThrow(() => PathGuard.CheckEmbedded(JObject.Parse("{\"state\":{\"imagePath\":\"\",\"id\":\"studio\"}}")));
        }

        [Test]
        public void BrokenVmdIsReported()
        {
            Directory.CreateDirectory(PathGuard.DataRoot);
            var path = PathGuard.DataRoot + "/broken-test.vmd";
            File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            try { Assert.AreEqual("invalid_file", Code("mmd_inspect", new { path })); }
            finally { File.Delete(path); }
        }

        [Test]
        public void LockBlocksOtherWriters()
        {
            var token = (string)Ok("studio_lock", new { seconds = 30 })["lock"];
            try
            {
                Assert.AreEqual("locked", Code("light_apply_preset", new { id = "x" }));
                Assert.IsNotNull(Ok("studio_get_status"));
            }
            finally { Ok("studio_unlock", new { @lock = token }); }
        }

        [Test]
        public void ProjectFileCannotInjectEncoderArgumentsOrPaths()
        {
            var p = VideoProject.Parse("{\"output\":{\"format\":\"x/../../t.mp4\",\"codec\":\"h264\",\"encoder\":\"nvenc -f null -\",\"name\":\"..\"}}");
            Assert.AreEqual("mp4", p.output.format);
            Assert.AreEqual("cpu", p.output.encoder);
            Assert.AreEqual("video", p.output.name);
            Assert.IsNotNull(FFmpeg.Validate(new OutputSettings { encoder = "nvenc -f null -" }));
            Assert.Throws<System.ArgumentException>(() => RenderJob.FreePath(Path.GetTempPath(), "a", "./x"));
        }

        [Test]
        public void ResourcesAndPrompts()
        {
            var list = (JArray)Legacy("resources/list").body["result"]["resources"];
            Assert.GreaterOrEqual(list.Count, 8);
            var read = Legacy("resources/read", new JObject { ["uri"] = "ymi://presets/poses?limit=3" }).body["result"]["contents"][0];
            Assert.AreEqual(3, ((JArray)JObject.Parse((string)read["text"])["items"]).Count);
            Assert.AreEqual(-32002, (int)Legacy("resources/read", new JObject { ["uri"] = "ymi://nope" }).body["error"]["code"]);
            Assert.AreEqual(8, ((JArray)Legacy("prompts/list").body["result"]["prompts"]).Count);
            Assert.IsNotNull(Legacy("prompts/get", new JObject { ["name"] = "mmd_video" }).body["result"]["messages"]);
        }

        [Test]
        public void ShootsAMannequinThroughTools()
        {
            if (Object.FindObjectsOfType<Animator>().Length > 0 || StudioWindow.Instance(false) != null)
                Assert.Ignore("空のシーンで、スタジオを閉じた状態のときだけ実行します。");
            McpServer.Level = Access.Edit;
            GameObject mannequin = null;
            try
            {
                Ok("avatar_add", new { mannequin = true });
                mannequin = GameObject.Find("YmiMannequin");
                var poses = Ok("pose_list", new { limit = 200 })["items"];
                Ok("pose_apply", new { id = (string)poses.Last()["id"] });
                Ok("expression_apply", new { id = (string)Ok("expression_list")["items"][1]["id"] });
                Ok("camera_apply_preset", new { id = (string)Ok("camera_list")["items"][0]["id"] });
                Ok("light_apply_preset", new { id = (string)Ok("light_list")["items"][1]["id"] });
                Ok("background_apply", new { id = (string)Ok("background_list")["items"][1]["id"] });
                Ok("shadow_update", new { strength = 0.8 });
                var preview = Call("capture_preview", new { width = 320 });
                Assert.IsFalse((bool)preview["isError"], preview["structuredContent"].ToString());
                Assert.AreEqual("image", (string)preview["content"][1]["type"]);
                var face = Call("capture_preview", new { width = 640, region = "face" });
                Assert.IsFalse((bool)face["isError"], face["structuredContent"].ToString());
                var photo = Ok("capture_photo", new { name = "mcp-test", width = 256, height = 320 });
                Assert.IsTrue(File.Exists((string)photo["path"]));
                File.Delete((string)photo["path"]);
                Assert.AreEqual("confirmation_required", Code("video_new"));
                // 見えない面(色のアルファ0、影だけのメッシュ)は、被写界深度に使う距離へ描かないこと
                var studio = StudioWindow.Instance(false).Session;
                var head = studio.Rigs[0].Bone(HumanBodyBones.Head);
                var ghost = GameObject.CreatePrimitive(PrimitiveType.Quad);
                var material = new Material(Shader.Find("Standard")) { renderQueue = 3000, color = Color.white };
                var renderer = ghost.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                ghost.transform.SetParent(head, false);
                ghost.transform.position = head.position + (studio.Camera.transform.position - head.position) * 0.5f;
                ghost.transform.rotation = studio.Camera.transform.rotation;
                renderer.enabled = false;
                var without = Depth(studio);
                renderer.enabled = true;
                Assert.Greater(Changed(without, Depth(studio)), 0, "見える面が距離に描かれていません(テストが効いていません)");
                material.color = new Color(1, 1, 1, 0);
                Assert.AreEqual(0, Changed(without, Depth(studio)), "色のアルファ0の面が距離に描かれています");
                material.color = Color.white;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                Assert.AreEqual(0, Changed(without, Depth(studio)), "影だけのメッシュが距離に描かれています");
                Object.DestroyImmediate(ghost);
                Object.DestroyImmediate(material);
                Ok("video_new", new { seconds = 1, width = 320, height = 320, confirm = true });
                Ok("timeline_add_keyframe", new { target = "camera0", channel = "focal", seconds = 0.5, value = 70 });
                Assert.IsNotNull(Ok("timeline_get")["tracks"]);
                var sheet = Call("video_frame", new { sheet = 4, width = 160 });
                Assert.IsFalse((bool)sheet["isError"], sheet["structuredContent"].ToString());
                Ok("studio_undo", new { video = true });
                Assert.AreEqual(0, ((JArray)Ok("timeline_get")["tracks"]).Count(t => (string)t["channel"] == "focal"));
                Ok("studio_undo");
            }
            finally
            {
                var window = StudioWindow.Instance(false);
                if (window != null) Object.DestroyImmediate(window);
                if (mannequin != null) Object.DestroyImmediate(mannequin);
            }
        }
    }
}

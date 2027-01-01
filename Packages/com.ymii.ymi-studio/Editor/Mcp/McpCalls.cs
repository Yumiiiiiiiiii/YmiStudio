using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio.Mcp
{
    /// <summary>ツール呼び出し・リソース・プロンプト。ツールとリソースはメインスレッドで呼ぶ。</summary>
    public static class McpCalls
    {
        // ---- 排他(複数のAIが同時に変更しないようにする任意のロック) ----
        static string lockToken;
        static double lockUntil;
        static bool Locked => lockToken != null && EditorApplication.timeSinceStartup < lockUntil;

        static readonly Tool[] LockTools =
        {
            new Tool
            {
                name = "studio_lock", access = Access.Capture,
                description = "一連の操作の間、他のAIからの変更を止める。返る lock を以後の変更系ツールの引数に付ける。時間が過ぎると自動で解除。",
                parameters = new[] { new Param { name = "seconds", type = "integer", description = "秒(既定60)", min = 5, max = 300 } },
                run = a =>
                {
                    lockToken = Guid.NewGuid().ToString("N").Substring(0, 12);
                    var seconds = a.Int("seconds", 60);
                    lockUntil = EditorApplication.timeSinceStartup + seconds;
                    return ToolResult.Of(new { @lock = lockToken, seconds });
                },
            },
            new Tool
            {
                name = "studio_unlock", access = Access.Capture, description = "studio_lock を解除する。", parameters = new Param[0],
                run = a => { lockToken = null; return ToolResult.Of(new { ok = true }); },
            },
        };

        static IEnumerable<Tool> Tools => LockTools.Concat(McpTools.All).Concat(McpExtensions.Tools);

        public static JArray ToolList() => new JArray(Tools.Select(t =>
        {
            var d = t.Describe();
            var properties = (JObject)d["inputSchema"]["properties"];
            if (t.access != Access.Read && t.name != "studio_lock")
                properties["lock"] = new JObject { ["type"] = "string", ["description"] = "studio_lock の値(ロック中のみ必要)" };
            if (t.destructive)
            {
                properties["confirm"] = new JObject { ["type"] = "boolean", ["description"] = "今の内容を置き換える/上書きすることを理解した上で true" };
                ((JArray)d["inputSchema"]["required"]).Add("confirm");
            }
            return d;
        }));

        static JObject Failure(string code, string message)
        {
            var data = new JObject { ["code"] = code, ["message"] = message };
            return new JObject { ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = data.ToString(Formatting.None) }), ["structuredContent"] = data, ["isError"] = true };
        }

        /// <summary>未知のツールは null。失敗は isError の結果として返す(AIが読んで直せるように)。</summary>
        public static JObject Call(string name, JObject arguments)
        {
            var tool = Tools.FirstOrDefault(t => t.name == name);
            if (tool == null) return null;
            var args = (JObject)arguments.DeepClone();
            var given = args["lock"]?.ToString();
            var confirmed = args["confirm"]?.Type == JTokenType.Boolean && (bool)args["confirm"];
            if (tool.access != Access.Read) args.Remove("lock");
            if (tool.destructive) args.Remove("confirm");
            try
            {
                if (tool.access > McpServer.Level)
                    throw new ToolError("forbidden", $"権限が足りません(必要: {tool.access}, 現在: {McpServer.Level})。利用者が Tools > Ymi Studio > MCP Settings で変更できます。");
                if (tool.destructive && !confirmed) throw new ToolError("confirmation_required", "confirm=true が必要です。利用者の依頼に沿う操作か確認してください。");
                tool.Validate(args);
                if (tool.access != Access.Read)
                {
                    if (Locked && given != lockToken) throw new ToolError("locked", "他の操作がロック中です。少し待ってください。");
                    if (EditorApplication.isCompiling) throw new ToolError("editor_busy", "コンパイル中です。終わってから呼んでください。");
                    if ((RenderQueue.Busy || RenderQueue.Jobs.Any(j => j.HoldsRuntime)) && tool.name != "render_cancel" && tool.name != "render_start")
                        throw new ToolError("busy_rendering", "出力中はスタジオを変更・撮影できません。render_get_status で待つか render_cancel してください。");
                }
                var result = tool.run(new Args(args));
                var content = new JArray(new JObject { ["type"] = "text", ["text"] = result.data.ToString(Formatting.None) });
                if (result.image != null) content.Add(new JObject { ["type"] = "image", ["data"] = Convert.ToBase64String(result.image), ["mimeType"] = result.mime });
                return new JObject { ["content"] = content, ["structuredContent"] = result.data, ["isError"] = false };
            }
            catch (ToolError e) { return Failure(e.Code, e.Message); }
            catch (Exception e)
            {
                Debug.LogException(e);
                return Failure("internal_error", "実行に失敗しました: " + e.GetType().Name + "。Unityのコンソールを確認してください。");
            }
        }

        // ---- リソース ----
        static readonly (string uri, string name, string description)[] Resources =
        {
            ("ymi://studio/status", "status", "スタジオの状態"),
            ("ymi://studio/capabilities", "capabilities", "権限とツールの一覧"),
            ("ymi://avatars", "avatars", "アバター一覧"),
            ("ymi://presets/poses", "poses", "ポーズ一覧(?offset=&limit=&query=)"),
            ("ymi://presets/backgrounds", "backgrounds", "背景一覧(?offset=&limit=&query=)"),
            ("ymi://timeline/current", "timeline", "現在の動画プロジェクト"),
            ("ymi://render/jobs", "render-jobs", "出力ジョブ"),
            ("ymi://diagnostics", "diagnostics", "直近の失敗と警告"),
        };

        static readonly (string part, string tool, string what)[] AvatarParts =
        {
            ("bones", "avatar_inspect", "bones"), ("expressions", "avatar_inspect", "blendshapes"),
            ("physbones", "physbone_list", null), ("exmenu", "exmenu_get_parameters", null),
        };

        public static JArray ResourceList() => new JArray(Resources.Select(r => new JObject { ["uri"] = r.uri, ["name"] = r.name, ["description"] = r.description, ["mimeType"] = "application/json" }));

        public static JArray ResourceTemplates() => new JArray(AvatarParts.Select(p => new JObject
        {
            ["uriTemplate"] = "ymi://avatars/{actor}/" + p.part, ["name"] = "avatar-" + p.part,
            ["description"] = "アバター(actor=0|1)の" + p.part + "(?offset=&limit=&query=)", ["mimeType"] = "application/json",
        }));

        public static JToken ReadResource(string uri)
        {
            var at = uri.IndexOf('?');
            var path = at < 0 ? uri : uri.Substring(0, at);
            var args = new JObject();
            foreach (var pair in at < 0 ? new string[0] : uri.Substring(at + 1).Split('&'))
            {
                var kv = pair.Split(new[] { '=' }, 2);
                if (kv.Length != 2) continue;
                if (kv[0] == "query") args["query"] = Uri.UnescapeDataString(kv[1]);
                else if ((kv[0] == "offset" || kv[0] == "limit") && int.TryParse(kv[1], out var n)) args[kv[0]] = n;
            }
            JToken Run(string tool, JObject a) => Call(tool, a)["structuredContent"];
            switch (path)
            {
                case "ymi://studio/status": return Run("studio_get_status", new JObject());
                case "ymi://studio/capabilities":
                    return new JObject
                    {
                        ["version"] = McpServer.Version, ["access"] = McpServer.Level.ToString(), ["protocols"] = new JArray(new[] { McpServer.Modern }.Concat(McpServer.Legacy)),
                        ["tools"] = new JArray(Tools.Select(t => new JObject { ["name"] = t.name, ["access"] = t.access.ToString() })),
                    };
                case "ymi://avatars": return Run("avatar_list", new JObject());
                case "ymi://presets/poses": return Run("pose_list", args);
                case "ymi://presets/backgrounds": return Run("background_list", args);
                case "ymi://timeline/current": return Run("timeline_get", new JObject());
                case "ymi://render/jobs": return Run("render_get_status", new JObject());
                case "ymi://diagnostics": return Run("studio_get_errors", new JObject());
            }
            foreach (var actor in new[] { 0, 1 })
                foreach (var p in AvatarParts)
                    if (path == $"ymi://avatars/{actor}/{p.part}")
                    {
                        args["actor"] = actor;
                        if (p.what != null) args["what"] = p.what;
                        return Run(p.tool, args);
                    }
            return null;
        }

        // ---- プロンプト ----
        const string Common = "Ymi Studio のツールで進めてください。最初に studio_get_status で状態を確認し、アバターが未選択なら avatar_list と avatar_add を使います。" +
            "変更のたびに capture_preview で見た目を確認し、顔は region=face で見ます。元のアバターは変更されません。\n\n";

        static readonly (string name, string description, string body)[] Prompts =
        {
            ("portrait_photo", "1人のポートレート撮影", "1. camera_apply_preset でバストアップ寄りの構図 2. pose_apply と expression_apply 3. light_apply_preset と background_apply 4. 顔の影と視線を確認して capture_photo。"),
            ("pair_photo", "2人撮影", "1. avatar_add で actor=0 と 1 2. pose_list kind=duo から選び pose_apply duo=true 3. 手や体の貫通を複数の構図で確認し、avatar_set_transform で直す 4. capture_photo。"),
            ("avatar_showcase", "アバター紹介の画像一式", "全身・バストアップ・顔・背面(camera_set yaw=180)の4枚を、同じ照明と背景で capture_photo してください。"),
            ("mmd_video", "MMDモーションから動画を作る", "1. mmd_inspect で内容確認 2. mmd_import(モーション → カメラ → 表情 → 音声) 3. mmd_get_mapping で未対応モーフを確認 4. mmd_seek と capture_preview で足の接地・腕の貫通を確認し mmd_update_settings で調整 5. mmd_build_video 6. video_frame sheet=12 で全体確認 7. render_start し render_get_status で完了まで確認。利用許諾を確認できた素材だけを使ってください。"),
            ("cinematic_video", "カメラワークのある短い動画", "1. video_new で長さを決める 2. timeline_add_keyframe で camera0 の position/focal などを打つ 3. video_frame sheet=9 で確認 4. render_start。"),
            ("outfit_showcase", "衣装の紹介", "avatar_inspect what=outfit でパーツを確認し、avatar_set_outfit で切り替えながら同じ構図で撮影してください。終わったら表示を元に戻してください。"),
            ("lighting_adjustment", "照明の調整", "light_list から近い雰囲気を適用し、light_update と shadow_update で少しずつ直します。変更前後を capture_preview で比べてください。"),
            ("physbone_adjustment", "揺れ物の調整", "physbone_list を確認し、physbone_update と wind_set で調整します。撮影用の近似であり、VRChat内の挙動と同じではないことを伝えてください。"),
        };

        public static JArray PromptList() => new JArray(Prompts.Select(p => new JObject
        {
            ["name"] = p.name, ["description"] = p.description,
            ["arguments"] = new JArray(new JObject { ["name"] = "request", ["description"] = "希望する内容", ["required"] = false }),
        }));

        public static JObject GetPrompt(string name, JObject arguments)
        {
            var p = Prompts.FirstOrDefault(x => x.name == name);
            if (p.name == null) return null;
            var request = arguments?["request"]?.ToString();
            var text = Common + p.body + (string.IsNullOrEmpty(request) ? "" : "\n\n希望: " + request.Substring(0, Math.Min(request.Length, 1000)));
            return new JObject
            {
                ["description"] = p.description,
                ["messages"] = new JArray(new JObject { ["role"] = "user", ["content"] = new JObject { ["type"] = "text", ["text"] = text } }),
            };
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Ymi.PhotoStudio.Mmd;

namespace Ymi.PhotoStudio.Mcp
{
    public static partial class McpTools
    {
        static ToolResult Ok(string message) => ToolResult.Of(new { ok = true, message });

        static IEnumerable<GameObject> SceneAvatars() =>
            UnityEngine.Object.FindObjectsOfType<Animator>(true)
                .Where(x => x.gameObject.scene.IsValid() && AvatarRig.Validate(x.gameObject) == null)
                .Select(x => x.gameObject);

        static VideoView Video()
        {
            if (Window.ApiAvatars.All(x => x == null)) throw new ToolError("avatar_not_found", "アバターがありません。先に avatar_add を呼んでください。");
            return Window.ApiVideo();
        }

        static ToolResult History(Args a, bool redo)
        {
            if (a.Flag("video"))
            {
                var v = Video();
                if (redo ? !v.CanRedo : !v.CanUndo) throw new ToolError("nothing_to_undo", "戻せる動画の操作がありません。");
                if (redo) v.Redo(); else v.Undo();
            }
            else
            {
                var w = Window;
                if (redo ? !w.CanRedo : !w.CanUndo) throw new ToolError("nothing_to_undo", "戻せる操作がありません。");
                if (redo) w.Redo(); else w.Undo();
                w.ApiRefresh();
            }
            return Ok(redo ? "やり直しました" : "取り消しました");
        }

        static List<Tool> Build() => new List<Tool>
        {
            // ---- スタジオ ----
            T("studio_get_status", Access.Read, "スタジオの状態(アバター、ポーズ、表情、カメラ、出力中かどうか、権限)を返す。最初に呼ぶ。",
                a => new ToolResult { data = Status() }),
            T("studio_get_errors", Access.Read, "直近のツールの失敗と、Studioの警告を返す。",
                a => ToolResult.Of(new { errors = McpServer.RecentErrors(), avatarWarnings = StudioWindow.Instance(false)?.Session.Rigs.SelectMany(r => r.Warnings).Distinct().ToArray() ?? new string[0] })),
            T("studio_undo", Access.Capture, "直前の操作を取り消す。video=true は動画プロジェクトの操作(video_*, timeline_*)を取り消す。", a => History(a, false), B("video", "動画の操作を取り消す")),
            T("studio_redo", Access.Capture, "取り消した操作をやり直す。video=true は動画の操作。", a => History(a, true), B("video", "動画の操作をやり直す")),
            T("studio_save_project", Access.Edit, "撮影セット(video=true なら動画プロジェクト)を YmiPhotoStudioData に保存する。同名は上書き。", a =>
            {
                var video = a.Flag("video");
                var folder = PathGuard.DataRoot + (video ? "/videos" : "/projects");
                Directory.CreateDirectory(folder);
                var path = folder + "/" + PathGuard.Name(a.Str("name"), "mcp") + ".json";
                if (video) Video().Save(path); else Window.SaveProject(path);
                return ToolResult.Of(new { path });
            }, S("name", "ファイル名(拡張子なし)", true), B("video", "動画プロジェクトを保存")).Destructive(),
            T("studio_load_project", Access.Edit, "保存した撮影セット/動画プロジェクトを読み込み、今の状態を置き換える(Undo可)。", a =>
            {
                var video = a.Flag("video");
                var path = PathGuard.Read(PathGuard.DataRoot + (video ? "/videos/" : "/projects/") + PathGuard.Name(a.Str("name"), "mcp") + ".json");
                if (new FileInfo(path).Length > 8 << 20) throw new ToolError("too_large", "ファイルが大きすぎます。");
                PathGuard.CheckEmbedded(JObject.Parse(File.ReadAllText(path)));
                if (!(video ? Video().Load(path) : Window.LoadProject(path))) throw new ToolError("load_failed", "読み込めないファイルです。");
                return Ok("読み込みました");
            }, S("name", "ファイル名(拡張子なし)", true), B("video", "動画プロジェクトを読み込む")).Destructive(),

            // ---- アバター ----
            T("avatar_list", Access.Read, "シーンにあるHumanoidアバターと、選択中のアバターの一覧。", a => ToolResult.Of(new
            {
                selected = Window.ApiAvatars.Where(x => x != null).Select(x => x.name).ToArray(),
                scene = SceneAvatars().Select(x => new { name = x.name, id = GlobalObjectId.GetGlobalObjectIdSlow(x).ToString() }).ToArray(),
            })),
            T("avatar_add", Access.Edit, "シーンのアバターを撮影対象にする。元のアバターは変更しない。mannequin=true は確認用の人型をシーンに作って選ぶ。", a =>
            {
                GameObject go;
                if (a.Flag("mannequin"))
                {
                    go = SceneAvatars().FirstOrDefault(x => x.name == "YmiMannequin");
                    if (go == null) { go = Mannequin.Create(); Undo.RegisterCreatedObjectUndo(go, "Create mannequin"); }
                }
                else
                {
                    var key = a.Str("name") ?? throw new ToolError("invalid_argument", "name か mannequin を指定してください。");
                    go = SceneAvatars().FirstOrDefault(x => x.name == key || GlobalObjectId.GetGlobalObjectIdSlow(x).ToString() == key);
                    if (go == null) throw new ToolError("avatar_not_found", "そのアバターはシーンにありません: " + key);
                }
                var slot = a.Int("actor");
                if (slot == 1 && Window.ApiAvatars.All(x => x == null)) slot = 0;
                Window.SetAvatar(slot, go);
                Window.ApiEnsureRig();
                return ToolResult.Of(new { actor = slot, name = go.name });
            }, S("name", "avatar_list の name か id"), B("mannequin", "確認用マネキンを使う"), Actor),
            T("avatar_bake", Access.Edit, "撮影中のアバターに Modular Avatar などをビルドで反映した複製をシーンに作り、差し替える。元のアバターは変更しない。生成アセットは Assets/ZZZ_GeneratedAssets に残る。", a =>
            {
                ActorOf(a);
                var slot = a.Int("actor");
                GameObject baked;
                try { baked = AvatarBake.Bake(Window.ApiAvatars[slot]); }
                catch (Exception e) { throw new ToolError("bake_failed", (e.InnerException ?? e).Message); }
                Window.SetAvatar(slot, baked);
                Window.ApiEnsureRig();
                return ToolResult.Of(new { actor = slot, name = baked.name });
            }, Actor),
            T("avatar_remove", Access.Capture, "撮影対象から外す(シーンのオブジェクトは消さない)。", a =>
            {
                ActorOf(a);
                Window.SetAvatar(a.Int("actor"), null);
                return Ok("外しました");
            }, Actor),
            T("avatar_inspect", Access.Read, "アバターの情報。what=bones / blendshapes / materials / outfit / summary。一覧はページ分割。", a =>
            {
                var rig = RigOf(a);
                switch (a.Str("what", "summary"))
                {
                    case "bones": return Listed(a, Enumerable.Range(0, (int)HumanBodyBones.LastBone).Select(i => (HumanBodyBones)i).Where(b => rig.Bone(b) != null),
                        b => b.ToString(), b => new { bone = b.ToString(), transform = rig.Bone(b).name, position = A3(rig.Bone(b).position) });
                    case "blendshapes": return Listed(a, rig.Renderers.SelectMany(r => Enumerable.Range(0, r.sharedMesh.blendShapeCount)
                            .Select(i => (renderer: r.name, shape: r.sharedMesh.GetBlendShapeName(i), value: r.GetBlendShapeWeight(i)))),
                        x => x.renderer + "/" + x.shape, x => new { x.renderer, x.shape, x.value });
                    case "materials": return Listed(a, rig.Renderers.SelectMany(r => r.sharedMaterials.Where(m => m != null).Select(m => (renderer: r.name, material: m.name, shader: m.shader.name))),
                        x => x.renderer + "/" + x.material, x => new { x.renderer, x.material, x.shader });
                    case "outfit": return Listed(a, rig.Root.GetComponentsInChildren<Renderer>(true), r => r.name, r => new { name = r.name, visible = r.enabled });
                    default: return ToolResult.Of(new
                    {
                        name = rig.Source.name, height = rig.Height, eyeHeight = rig.EyeHeight, legLength = rig.LegLength,
                        renderers = rig.Renderers.Count, faceMesh = rig.Face?.name, blendshapes = rig.Face?.sharedMesh.blendShapeCount ?? 0,
                        physBoneChains = rig.Physics.Count, warnings = rig.Warnings,
                    });
                }
            }, new[] { Actor, S("what", "調べる内容", false, "summary", "bones", "blendshapes", "materials", "outfit") }.Concat(Paging).ToArray()),
            T("avatar_set_transform", Access.Capture, "撮影上の位置・向き・大きさを変える。", a =>
            {
                var actor = ActorOf(a);
                Edit("transform", () =>
                {
                    actor.position = a.Vec("position", actor.position);
                    actor.yaw = a.Num("yaw", actor.yaw);
                    actor.scale = a.Num("scale", actor.scale);
                });
                return Ok("変更しました");
            }, Actor, V("position", "[x,y,z] m"), N("yaw", "向き(度)", -360, 360), N("scale", "大きさ", 0.2, 3)),
            T("avatar_set_outfit", Access.Capture, "衣装(Renderer)の表示を切り替える。", a =>
            {
                var rig = RigOf(a);
                var actor = ActorOf(a);
                var name = a.Str("renderer");
                if (rig.Root.GetComponentsInChildren<Renderer>(true).All(r => r.name != name)) throw new ToolError("not_found", "そのパーツはありません: " + name);
                var visible = a.Flag("visible");
                Edit("outfit", () =>
                {
                    actor.hiddenRenderers.Remove(name);
                    actor.shownRenderers.Remove(name);
                    (visible ? actor.shownRenderers : actor.hiddenRenderers).Add(name);
                });
                return Ok("切り替えました");
            }, Actor, S("renderer", "avatar_inspect what=outfit の name", true), B("visible", "表示するか(省略は非表示)")),

            // ---- ポーズ ----
            T("pose_list", Access.Read, "ポーズ一覧。kind=single(1人) / duo(2人) / hand(手の形)。", a =>
            {
                switch (a.Str("kind", "single"))
                {
                    case "duo": return Listed(a, PoseLibrary.Duos, d => d.id + " " + d.name, d => new { d.id, d.name, d.category });
                    case "hand": return Listed(a, HandPresets.All, d => d.id + " " + d.name, d => new { d.id, d.name });
                    default: return Listed(a, PoseLibrary.All, d => d.id + " " + d.name + " " + d.category, d => new { d.id, d.name, d.category });
                }
            }, new[] { S("kind", "種類", false, "single", "duo", "hand") }.Concat(Paging).ToArray()),
            T("pose_apply", Access.Capture, "ポーズを適用する。id は pose_list の値。duo=true は2人ポーズ(2人必要)。", a =>
            {
                var id = a.Str("id");
                if (a.Flag("duo"))
                {
                    if (!Window.ApiApplyDuo(id)) throw new ToolError("not_found", "2人ポーズを適用できません。idと、アバターが2人いることを確認してください。");
                    Window.ApiRefresh();
                    return Ok("2人ポーズを適用しました");
                }
                var actor = ActorOf(a);
                if (PoseLibrary.All.All(p => p.id != id)) throw new ToolError("not_found", "そのポーズはありません: " + id);
                Edit("pose", () => { ShotPresets.SetPose(actor, id); actor.mirror = a.Flag("mirror", actor.mirror); });
                return Ok("適用しました");
            }, Actor, S("id", "ポーズID", true), B("mirror", "左右反転"), B("duo", "2人ポーズ")),
            T("pose_set_bone", Access.Capture, "Humanoidボーンにワールド回転の追加量(度)を指定する。[0,0,0] で解除。", a =>
            {
                var actor = ActorOf(a);
                if (!Enum.TryParse(a.Str("bone"), out HumanBodyBones bone) || RigOf(a).Bone(bone) == null) throw new ToolError("not_found", "そのボーンはありません。");
                var euler = a.Vec("euler");
                Edit("bone", () =>
                {
                    actor.boneOffsets.RemoveAll(o => o.bone == (int)bone);
                    if (euler != Vector3.zero) actor.boneOffsets.Add(new BoneOffset { bone = (int)bone, euler = euler });
                });
                return Ok("変更しました");
            }, Actor, S("bone", "例: Head, LeftUpperArm", true), V("euler", "[x,y,z] 度")),
            T("pose_set_hand", Access.Capture, "手の形を変える。", a =>
            {
                var actor = ActorOf(a);
                var id = a.Str("id");
                if (id != "" && HandPresets.All.All(h => h.id != id)) throw new ToolError("not_found", "その手の形はありません。");
                Edit("hand", () => { if (a.Str("side") == "left") actor.handLeft = id; else actor.handRight = id; });
                return Ok("変更しました");
            }, Actor, S("side", "左右", true, "left", "right"), S("id", "pose_list kind=hand の id(空でポーズの指定に戻す)", true)),
            T("pose_reset", Access.Capture, "ポーズ・手・ボーンの調整を初期状態に戻す。", a =>
            {
                var actor = ActorOf(a);
                Edit("pose-reset", () =>
                {
                    ShotPresets.SetPose(actor, "natural_stand");
                    actor.mirror = false; actor.handLeft = actor.handRight = ""; actor.boneOffsets.Clear(); actor.clipPath = "";
                });
                return Ok("戻しました");
            }, Actor),

            // ---- 表情と視線 ----
            T("expression_list", Access.Read, "内蔵の表情一覧。", a => Listed(a, ExpressionLibrary.All, e => e.id + " " + e.name, e => new { e.id, e.name }), Paging),
            T("expression_apply", Access.Capture, "表情を適用する。", a =>
            {
                var actor = ActorOf(a);
                var id = a.Str("id");
                if (ExpressionLibrary.All.All(e => e.id != id)) throw new ToolError("not_found", "その表情はありません: " + id);
                Edit("expression", () => { actor.expressionId = id; actor.expressionWeight = a.Num("weight", 1); actor.shapes.Clear(); });
                return Ok("適用しました");
            }, Actor, S("id", "表情ID", true), N("weight", "強さ", 0, 1)),
            T("expression_set_blendshape", Access.Capture, "BlendShapeを直接指定する。", a =>
            {
                var rig = RigOf(a);
                var actor = ActorOf(a);
                var renderer = a.Str("renderer", rig.Face?.name);
                var shape = a.Str("shape");
                var target = rig.Renderers.FirstOrDefault(r => r.name == renderer);
                if (target == null || target.sharedMesh.GetBlendShapeIndex(shape) < 0) throw new ToolError("not_found", "そのBlendShapeはありません。avatar_inspect what=blendshapes で確認してください。");
                Edit("shape", () =>
                {
                    actor.shapes.RemoveAll(s => s.renderer == renderer && s.shape == shape);
                    actor.shapes.Add(new ShapeOverride { renderer = renderer, shape = shape, value = a.Num("value") });
                });
                return Ok("変更しました");
            }, Actor, S("renderer", "省略時は顔のメッシュ"), S("shape", "BlendShape名", true), N("value", "0〜100", 0, 100, true)),
            T("expression_set_gaze", Access.Capture, "視線と顔の向き。", a =>
            {
                var actor = ActorOf(a);
                Edit("gaze", () =>
                {
                    if (a.Has("headToCamera")) actor.headToCamera = a.Num("headToCamera");
                    if (a.Has("eyesToCamera")) actor.eyesToCamera = a.Num("eyesToCamera");
                    actor.headYaw = a.Num("headYaw", actor.headYaw);
                    actor.headPitch = a.Num("headPitch", actor.headPitch);
                    if (a.Has("headToCamera") || a.Has("eyesToCamera")) actor.gaze = GazeMode.Camera;
                });
                return Ok("変更しました");
            }, Actor, N("headToCamera", "顔をカメラへ向ける割合", 0, 1), N("eyesToCamera", "視線の割合", 0, 1), N("headYaw", "顔の左右(度)", -80, 80), N("headPitch", "顔の上下(度)", -50, 50)),
            T("expression_reset", Access.Capture, "表情とBlendShapeの指定を戻す。", a =>
            {
                var actor = ActorOf(a);
                Edit("expression-reset", () => { actor.expressionId = "smile"; actor.expressionWeight = 1; actor.shapes.Clear(); });
                return Ok("戻しました");
            }, Actor),

            // ---- EXメニュー(Play Modeのみ) ----
            T("exmenu_get_parameters", Access.Read, "EXメニュー接続中のパラメーターと値。先に exmenu_connect が必要(Play Modeのみ)。", a =>
            {
                ActorOf(a);
                var i = a.Int("actor");
                var runtime = Window.RuntimeOf(i) ?? throw new ToolError("exmenu_unavailable", "EXメニューに未接続です。Play Modeで exmenu_connect を呼んでください(Av3Emulatorが必要)。");
                return Listed(a, runtime.Parameters, p => p.name, p => new { p.name, p.type, value = runtime.Get(p.name) });
            }, new[] { Actor }.Concat(Paging).ToArray()),
            T("exmenu_connect", Access.Capture, "アバターのEXメニューに接続する。Play Mode と Av3Emulator が必要。", a =>
            {
                ActorOf(a);
                if (Window.RuntimeOf(a.Int("actor")) == null)
                {
                    var error = Window.ConnectEx(a.Int("actor"));
                    if (error != null) throw new ToolError("exmenu_unavailable", error);
                }
                return Ok("接続しています");
            }, Actor),
            T("exmenu_set_parameter", Access.Capture, "EXメニューのパラメーターを変える(Toggle/Radial)。Play Modeのみ。", a =>
            {
                ActorOf(a);
                var i = a.Int("actor");
                var runtime = Window.RuntimeOf(i) ?? throw new ToolError("exmenu_unavailable", "EXメニューに未接続です。exmenu_connect を先に呼んでください。");
                if (!runtime.Has(a.Str("name"))) throw new ToolError("not_found", "そのパラメーターはありません。");
                Window.SetExParameter(i, a.Str("name"), a.Num("value"));
                return Ok("設定しました");
            }, Actor, S("name", "パラメーター名", true), N("value", "値(Toggleは0/1)", -1, 255, true)),

            // ---- 揺れ物と風 ----
            T("physbone_list", Access.Read, "アバターのPhysBoneの一覧。", a =>
            {
                var rig = RigOf(a);
                var actor = ActorOf(a);
                return Listed(a, rig.Physics, c => c.id, c => new { c.id, overridden = actor.physics.chains.Any(x => x.id == c.id) });
            }, new[] { Actor }.Concat(Paging).ToArray()),
            T("physbone_update", Access.Capture, "撮影用の揺れ物シミュレーションの設定(VRChat本体とは同じにならない)。", a =>
            {
                var actor = ActorOf(a);
                Edit("physbone", () =>
                {
                    var p = actor.physics;
                    p.enabled = a.Flag("enabled", p.enabled);
                    p.gravityScale = a.Num("gravityScale", p.gravityScale);
                    p.damping = a.Num("damping", p.damping);
                });
                return Ok("変更しました");
            }, Actor, B("enabled", "揺れ物を動かす"), N("gravityScale", "重力の倍率", -2, 3), N("damping", "減衰の倍率", 0.1, 1.9)),
            T("wind_set", Access.Capture, "風を設定する。preset は 0 から。", a =>
            {
                var index = a.Int("preset");
                Edit("wind", () => { Wind.Preset(index, State.wind, out _, out _); foreach (var actor in State.actors) actor.physics.enabled = true; });
                return Ok("風を設定しました");
            }, I("preset", "風のプリセット番号", 0, 8, true)),

            // ---- カメラ ----
            T("camera_list", Access.Read, "構図プリセットの一覧。", a => Listed(a, Framing.All, f => f.id + " " + f.name, f => new { f.id, f.name, f.focal }), Paging),
            T("camera_apply_preset", Access.Capture, "構図プリセット(全身・バストアップ等)でアバターに合わせる。", a =>
            {
                var id = a.Str("id");
                if (Framing.All.All(f => f.id != id)) throw new ToolError("not_found", "その構図はありません: " + id);
                Edit("framing", () => Framing.ApplyPreset(State.camera, id));
                return Ok("適用しました");
            }, S("id", "構図ID", true)),
            T("camera_set", Access.Capture, "カメラを調整する。position/euler を指定すると自由カメラになる。", a =>
            {
                Edit("camera", () =>
                {
                    var c = State.camera;
                    if (a.Has("position") || a.Has("euler"))
                    {
                        if (!c.free)
                        {
                            Window.ApiEnsureRig();
                            c.position = Window.Session.Camera.transform.position;
                            c.euler = Window.Session.Camera.transform.eulerAngles;
                        }
                        c.free = true;
                        c.position = a.Vec("position", c.position);
                        c.euler = a.Vec("euler", c.euler);
                    }
                    c.focalLength = a.Num("focalLength", c.focalLength);
                    c.yaw = a.Num("yaw", c.yaw);
                    c.pitch = a.Num("pitch", c.pitch);
                    c.roll = a.Num("roll", c.roll);
                    c.zoom = a.Num("zoom", c.zoom);
                    if (a.Has("panX") || a.Has("panY")) c.pan = new Vector2(a.Num("panX", c.pan.x), a.Num("panY", c.pan.y));
                });
                return Ok("変更しました");
            }, V("position", "[x,y,z]"), V("euler", "[x,y,z] 度"), N("focalLength", "焦点距離mm", 10, 300), N("yaw", "回り込み角", -180, 180), N("pitch", "+で見下ろし", -85, 85),
                N("roll", "傾き", -180, 180), N("zoom", "1より大きいと寄る", 0.2, 5), N("panX", "画面の左右移動", -1, 1), N("panY", "画面の上下移動", -1, 1)),

            // ---- 背景・小物・光 ----
            T("background_list", Access.Read, "背景の一覧。", a => Listed(a, BackgroundLibrary.All, b => b.id + " " + b.name + " " + b.category, b => new { b.id, b.name, b.category }), Paging),
            T("background_apply", Access.Capture, "背景を切り替える。", a =>
            {
                var id = a.Str("id");
                if (BackgroundLibrary.All.All(b => b.id != id)) throw new ToolError("not_found", "その背景はありません: " + id);
                Edit("background", () => ShotPresets.SetBackground(State, id));
                return Ok("切り替えました");
            }, S("id", "背景ID", true)),
            T("background_update", Access.Capture, "背景の明るさ・回転・床・影。", a =>
            {
                Edit("background-update", () =>
                {
                    var b = State.background;
                    b.brightness = a.Num("brightness", b.brightness);
                    b.yaw = a.Num("yaw", b.yaw);
                    b.floor = a.Flag("floor", b.floor);
                    b.shadow = a.Flag("shadow", b.shadow);
                });
                return Ok("変更しました");
            }, N("brightness", "明るさ", 0, 3), N("yaw", "回転(度)", -180, 180), B("floor", "床を表示"), B("shadow", "床の影")),
            T("prop_list", Access.Read, "小物の一覧。", a => Listed(a, PropLibrary.All, p => p.id + " " + p.name, p => new { p.id, p.name, p.furniture }), Paging),
            T("prop_set", Access.Capture, "小物を追加する。clear=true で全部外す。", a =>
            {
                var actor = ActorOf(a);
                var id = a.Str("id");
                if (id != null && PropLibrary.Get(id) == null) throw new ToolError("not_found", "その小物はありません。");
                Edit("prop", () =>
                {
                    if (a.Flag("clear")) actor.props.Clear();
                    if (id != null) actor.props.Add(new PropState
                    {
                        id = id, attach = PropLibrary.Get(id).furniture ? -1 : (int)HumanBodyBones.RightHand,
                        position = a.Vec("position"), scale = a.Num("scale", 1),
                    });
                });
                return Ok("変更しました");
            }, Actor, S("id", "小物ID"), V("position", "持ち手からのずれ[x,y,z]"), N("scale", "大きさ", 0.1, 5), B("clear", "先に全部外す")),
            T("light_list", Access.Read, "照明プリセットの一覧。", a => Listed(a, LightingLibrary.All, l => l.id + " " + l.name, l => new { l.id, l.name }), Paging),
            T("light_apply_preset", Access.Capture, "照明プリセットを適用する。", a =>
            {
                var def = LightingLibrary.All.FirstOrDefault(l => l.id == a.Str("id")) ?? throw new ToolError("not_found", "その照明はありません。");
                Edit("lighting", () => State.lighting = def.make());
                return Ok("適用しました");
            }, S("id", "照明ID", true)),
            T("light_update", Access.Capture, "個別のライトを調整する。", a =>
            {
                Edit("light", () =>
                {
                    var l = State.lighting;
                    var name = a.Str("light");
                    var s = name == "fill" ? l.fill : name == "rim" ? l.rim : name == "back" ? l.back : name == "top" ? l.top : l.key;
                    s.enabled = a.Flag("enabled", s.enabled);
                    s.yaw = a.Num("yaw", s.yaw);
                    if (a.Has("yaw")) s.world = false;   // 指定した向きはカメラ基準
                    s.pitch = a.Num("pitch", s.pitch);
                    s.intensity = a.Num("intensity", s.intensity);
                    s.temperature = a.Num("temperature", s.temperature);
                    s.shadows = a.Flag("shadows", s.shadows);
                });
                return Ok("変更しました");
            }, S("light", "対象", true, "key", "fill", "rim", "back", "top"), B("enabled", "点灯"), N("yaw", "0=正面", -180, 180), N("pitch", "高さ(度)", -90, 90),
                N("intensity", "強さ", 0, 4), N("temperature", "色温度K", 1500, 20000), B("shadows", "影を落とす")),
            T("shadow_update", Access.Capture, "影の濃さと柔らかさ。", a =>
            {
                Edit("shadow", () =>
                {
                    var s = State.shadow;
                    s.strength = a.Num("strength", s.strength);
                    s.soft = a.Flag("soft", s.soft);
                    s.ambient = a.Num("ambient", s.ambient);
                });
                return Ok("変更しました");
            }, N("strength", "影の濃さ", 0, 2), B("soft", "柔らかい影"), N("ambient", "環境光", 0, 3)),
            T("filter_apply", Access.Capture, "色味のフィルターを適用する。", a =>
            {
                var def = FilterLibrary.All.FirstOrDefault(f => f.id == a.Str("id")) ?? throw new ToolError("not_found", "そのフィルターはありません: " + string.Join(", ", FilterLibrary.All.Select(f => f.id)));
                Edit("filter", () => State.post = def.make());
                return Ok("適用しました");
            }, S("id", "フィルターID", true)),

            // ---- 撮影 ----
            T("capture_preview", Access.Capture, "今の状態を軽い画像で返す。変更のたびに呼んで見た目を確認する。region=face で顔を拡大。", Preview,
                I("width", "横幅(既定576)", 64, 1600), I("height", "縦(省略は撮影設定の比)", 64, 1600), B("transparent", "背景を透過(PNG)"),
                S("region", "範囲", false, "all", "face"), I("quality", "JPEG品質", 30, 95), Actor),
            T("capture_photo", Access.Capture, "撮影して YmiPhotos/mcp にPNG保存する(上書きしない)。", Photo,
                S("name", "ファイル名(拡張子なし)"), I("width", "横幅", 64, 8192), I("height", "縦", 64, 8192), B("transparent", "背景を透過")),

            // ---- 動画とタイムライン ----
            T("video_new", Access.Capture, "今の写真の状態から動画プロジェクトを作り直す(studio_undo video=true で戻せる)。", a =>
            {
                var v = Video();
                v.NewFromPhoto();
                var p = v.Project.Clone();
                if (a.Has("seconds")) { p.frames = Mathf.Max(2, p.Frame(a.Num("seconds"))); foreach (var c in p.clips) c.length = p.frames; }
                p.output.width = a.Int("width", p.output.width) / 2 * 2;
                p.output.height = a.Int("height", p.output.height) / 2 * 2;
                v.Replace(p);
                return Ok("作りました");
            }, N("seconds", "長さ(秒)", 0.1, 600), I("width", "出力の横", 64, 3840), I("height", "出力の縦", 64, 3840)).Destructive(),
            T("timeline_get", Access.Read, "動画プロジェクトの要約(長さ、クリップ、トラック、出力設定)。", a =>
            {
                var v = Video();
                var p = v.Project;
                return ToolResult.Of(new
                {
                    p.title, fps = p.Fps, p.frames, seconds = p.Duration, currentFrame = v.Frame, playing = v.Playing,
                    output = new { p.output.width, p.output.height, p.output.format, p.output.codec },
                    clips = p.clips.Select(c => new { c.actor, c.kind, id = c.kind == "mmd" ? Path.GetFileName(c.id) : c.id, c.start, c.length }),
                    tracks = p.tracks.Select(t => new { t.target, t.channel, keys = t.keys.Count }),
                    mmdCamera = string.IsNullOrEmpty(p.mmdCamera?.path) ? null : Path.GetFileName(p.mmdCamera.path),
                    audio = p.audio.Count,
                });
            }),
            T("timeline_set_time", Access.Capture, "現在のフレーム(seconds)へ移動する。", a => { var v = Video(); v.Seek(v.Project.Frame(a.Num("seconds"))); return Ok("移動しました"); },
                N("seconds", "秒", 0, 3600, true)),
            T("timeline_add_keyframe", Access.Capture, "指定時刻にキーを打つ。target は camera0 / actor0 / actor1 / scene。channel 例: position, yaw, focal, expression。", a =>
            {
                var v = Video();
                var channel = Channels.Get(a.Str("target"), a.Str("channel")) ?? throw new ToolError("not_found", "そのtarget/channelはありません。");
                if (v.Project.Find(a.Str("target"), a.Str("channel"))?.locked == true) throw new ToolError("locked", "そのトラックはロックされています。");
                v.Seek(v.Project.Frame(a.Num("seconds")));
                if (channel.text)
                {
                    if (!a.Has("text")) throw new ToolError("invalid_argument", "このchannelは text を指定します。");
                    v.AddKey(a.Str("target"), a.Str("channel"), null, a.Str("text"));
                }
                else
                {
                    var size = channel.get(v.Project.baseState, 0).Length;
                    var value = a.Has("vector") ? new[] { a.Vec("vector").x, a.Vec("vector").y, a.Vec("vector").z } : a.Has("value") ? new[] { a.Num("value") } : null;
                    if (value == null || value.Length != size) throw new ToolError("invalid_argument", $"このchannelの値は{size}個です({(size == 3 ? "vector" : "value")} を指定)。");
                    v.AddKey(a.Str("target"), a.Str("channel"), value);
                }
                return Ok("キーを打ちました");
            }, S("target", "対象", true, "camera0", "actor0", "actor1", "scene"), S("channel", "項目", true), N("seconds", "秒", 0, 3600, true),
                N("value", "数値"), V("vector", "位置など[x,y,z]"), S("text", "表情IDなど")),
            T("timeline_remove_keyframe", Access.Capture, "指定時刻のキーを消す。", a =>
            {
                var v = Video();
                var track = v.Project.Find(a.Str("target"), a.Str("channel")) ?? throw new ToolError("not_found", "そのトラックはありません。");
                var frame = v.Project.Frame(a.Num("seconds"));
                if (track.keys.All(k => k.frame != frame)) throw new ToolError("not_found", "その時刻にキーはありません。");
                v.Edit("mcp-remove-key", () => v.Project.Find(a.Str("target"), a.Str("channel")).keys.RemoveAll(k => k.frame == frame));
                return Ok("消しました");
            }, S("target", "対象", true), S("channel", "項目", true), N("seconds", "秒", 0, 3600, true)),
            T("timeline_play", Access.Capture, "エディター上で再生/停止する。", a => { Video().Play(a.Flag("play", true)); return Ok("切り替えました"); }, B("play", "false で停止")),
            T("video_frame", Access.Capture, "動画の指定時刻を画像で返す。sheet で複数時刻を1枚に並べる(開始・終了の比較にも使う)。", a =>
            {
                var v = Video();
                var p = v.Project;
                var engine = new VideoEngine();
                try
                {
                    engine.SetProject(p, Window.VideoRenderSources);
                    var width = a.Int("width", 384);
                    var height = Mathf.Max(64, Mathf.RoundToInt(width * p.output.height / (float)p.output.width));
                    var count = a.Int("sheet", 1);
                    var columns = Mathf.CeilToInt(Mathf.Sqrt(count));
                    var rows = Mathf.CeilToInt(count / (float)columns);
                    if ((long)width * columns * height * rows > 4096L * 4096) throw new ToolError("out_of_range", "画像が大きすぎます。width か sheet を小さくしてください。");
                    var sheet = new Texture2D(width * columns, height * rows, TextureFormat.RGB24, false);
                    var times = new float[count];
                    for (int i = 0; i < count; i++)
                    {
                        times[i] = count == 1 ? a.Num("seconds") : (float)(p.Time(p.frames - 1) * i / (count - 1));
                        var frame = Mathf.Clamp(p.Frame(times[i]), 0, p.frames - 1);
                        engine.BakeTo(p.Time(frame));
                        var rt = engine.RenderFrame(frame, width, height, CaptureMode.Full, false);
                        var previous = RenderTexture.active;
                        RenderTexture.active = rt;
                        sheet.ReadPixels(new Rect(0, 0, width, height), i % columns * width, (rows - 1 - i / columns) * height);
                        RenderTexture.active = previous;
                        RenderTexture.ReleaseTemporary(rt);
                    }
                    sheet.Apply();
                    var result = ToolResult.Of(new { times, columns, rows, duration = p.Duration });
                    result.image = Encode(sheet, false, 80, out result.mime);
                    return result;
                }
                finally { engine.Dispose(); }
            }, N("seconds", "時刻", 0, 3600), I("width", "1コマの横幅", 64, 1280), I("sheet", "並べる枚数(開始から終了まで等間隔)", 1, 36)),

            // ---- 出力 ----
            T("render_start", Access.Capture, "動画の出力を始め、すぐに jobId を返す。進捗は render_get_status。FFmpegが必要な形式がある。", a =>
            {
                var v = Video();
                var folder = PathGuard.DataRoot + "/videos/out";
                Directory.CreateDirectory(folder);
                var p = v.Project;
                var name = PathGuard.Name(a.Str("name"), "video");
                var format = a.Str("format", p.output.format);
                v.Edit("mcp-output", () =>
                {
                    var o = v.Project.output;
                    o.name = name; o.format = format;
                    if (a.Has("fps")) { o.fpsNum = a.Int("fps"); o.fpsDen = 1; }
                    o.start = a.Has("start") ? v.Project.Frame(a.Num("start")) : 0;
                    o.end = a.Has("end") ? v.Project.Frame(a.Num("end")) : 0;
                });
                if (!FFmpeg.IsSequence(v.Project.output) && !FFmpeg.Available) throw new ToolError("ffmpeg_missing", "FFmpegが見つかりません。format=png なら連番画像で出力できます。");
                var job = v.Enqueue(folder);
                return new ToolResult { data = Describe(job) };
            }, S("name", "ファイル名(拡張子なし)"), S("format", "形式", false, "mp4", "mov", "webm", "gif", "png", "pngalpha"), N("start", "開始秒", 0, 3600), N("end", "終了秒", 0, 3600), I("fps", "出力のフレームレート(省略時は今の出力設定)", 1, 240)),
            T("render_get_status", Access.Read, "出力ジョブの状態と進捗。jobId を省くと一覧。log=true でログも返す。", Status, S("jobId", "render_start の jobId"), B("log", "ログを含める")),
            T("render_cancel", Access.Capture, "出力を取り消す(完了した区間は残る)。", a =>
            {
                var job = JobOf(a.Str("jobId")) ?? throw new ToolError("job_not_found", "そのジョブは実行中の一覧にありません。");
                job.Cancel();
                return new ToolResult { data = Describe(job) };
            }, S("jobId", "ジョブID", true)),

            // ---- MMD ----
            T("mmd_inspect", Access.Read, "VMD/VPD/PMX/PMDの中身を調べる(種類、長さ、ボーン・モーフ数)。適用はしない。", a =>
            {
                var path = PathGuard.Read(a.Str("path"));
                try
                {
                    var extension = Path.GetExtension(path).ToLowerInvariant();
                    if (extension == ".pmx" || extension == ".pmd")
                    {
                        var m = MmdModel.Read(path);
                        return ToolResult.Of(new { kind = "model", m.name, vertices = m.vertices.Count, bones = m.bones.Count, materials = m.materials.Count, morphs = m.morphNames.Count, m.warnings });
                    }
                    if (extension != ".vmd" && extension != ".vpd") throw new ToolError("unsupported_format", "対応しているのは VMD / VPD / PMX / PMD です。");
                    var v = extension == ".vpd" ? VpdReader.Read(path) : VmdReader.Read(path);
                    return ToolResult.Of(new
                    {
                        kind = extension == ".vpd" ? "pose" : v.Kind, v.modelName, seconds = v.Seconds, frames = v.lastFrame,
                        bones = v.bones.Count, morphs = v.morphs.Keys.Take(80), cameraKeys = v.cameras.Count, lightKeys = v.lights.Count, shadowKeys = v.shadows.Count,
                    });
                }
                catch (InvalidDataException e) { throw new ToolError("invalid_file", e.Message); }
            }, S("path", "YmiPhotoStudioData からの相対パス、または許可フォルダ内の絶対パス", true)),
            T("mmd_native_capture", Access.Capture, "PMX/PMDをアバターを介さずに表示した画像を返す(MMD Native。物理演算は独自実装で、MMD本体との一致は未検証。遠いフレームは先頭から計算するため時間がかかる)。motion/face/cameraMotion はVMD。", a =>
            {
                string Optional(string key) => string.IsNullOrEmpty(a.Str(key)) ? null : PathGuard.Read(a.Str(key));
                var path = PathGuard.Read(a.Str("model"));
                var width = a.Int("width", 768);
                var height = a.Int("height", 768);
                try
                {
                    using (var viewer = MmdViewer.Open(path))
                    {
                        var motion = Optional("motion");
                        if (motion != null) viewer.Motion = Path.GetExtension(motion).ToLowerInvariant() == ".vpd" ? VpdReader.Read(motion) : VmdReader.Read(motion);
                        var face = Optional("face");
                        if (face != null) viewer.Face = VmdReader.Read(face);
                        var cameraMotion = Optional("cameraMotion");
                        if (cameraMotion != null) viewer.CameraMotion = VmdReader.Read(cameraMotion);
                        viewer.Yaw = a.Num("yaw");
                        viewer.Pitch = a.Num("pitch");
                        viewer.Zoom = a.Num("zoom", 1);
                        var frame = a.Num("frame");
                        viewer.Physics = a.Flag("physics", true);
                        var mode = Array.IndexOf(MmdSimSettings.Ids, a.Str("physicsMode", "mmd"));
                        if (mode < 0) throw new ToolError("invalid_argument", "physicsMode は " + string.Join(" / ", MmdSimSettings.Ids) + " のいずれかです。");
                        viewer.SimSettings = MmdSimSettings.Preset(mode);
                        // 物理の計算で Unity を長く止めない
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        viewer.Cancel = () => watch.Elapsed.TotalSeconds >= 30;
                        viewer.Pose(frame);
                        if (viewer.PhysicsActive && !viewer.PhysicsApplied && watch.Elapsed.TotalSeconds >= 30)
                            throw new ToolError("timeout", "物理演算が30秒で終わりません。小さいフレームを指定するか physics=false にしてください。");
                        var image = viewer.Render(frame, width, height);
                        var result = ToolResult.Of(new { viewer.Model.name, frame, lastFrame = viewer.LastFrame, physics = viewer.PhysicsApplied, warnings = viewer.Warnings.Take(20) });
                        try { result.image = image.EncodeToPNG(); }
                        finally { UnityEngine.Object.DestroyImmediate(image); }
                        return result;
                    }
                }
                catch (InvalidDataException e) { throw new ToolError("invalid_file", e.Message); }
            }, S("model", "PMX/PMD(YmiPhotoStudioData からの相対パス、または許可フォルダ内の絶対パス)", true), S("motion", "モーションVMD/VPD"), S("face", "表情VMD"),
               S("cameraMotion", "カメラVMD。無ければ全身が入る位置"), N("frame", "フレーム(30fps)", 0, 1000000), I("width", "横幅", 64, 2048), I("height", "高さ", 64, 2048),
               N("yaw", "カメラVMDが無いときの水平の向き(度)", -180, 180), N("pitch", "同じく上下の向き(度)", -89, 89), N("zoom", "同じく距離の倍率", 0.05, 20), B("physics", "剛体の物理演算を使う(既定は使う)"), S("physicsMode", "mmd(既定)/natural/stable/light/precise")),
            T("mmd_import", Access.Capture, "VMD/VPD/PMX/PMD/音声を読み込み、中身に応じて割り当てる。slot=face/lip で表情・リップとして扱う。", a =>
            {
                var actor = a.Int("actor");
                var path = PathGuard.Read(a.Str("path"));
                if (Path.GetExtension(path).ToLowerInvariant() != ".wav" && Path.GetExtension(path).ToLowerInvariant() != ".mp3" && Path.GetExtension(path).ToLowerInvariant() != ".ogg") ActorOf(a);
                Window.SelectedActor = actor;
                var result = Window.MmdImport(path, a.Str("slot"));
                if (!result.ok) throw new ToolError("invalid_file", result.message);
                Window.ApiRefresh();
                return ToolResult.Of(new { result.kind, result.message });
            }, S("path", "ファイル", true), S("slot", "割り当て先の指定", false, "face", "lip"), Actor),
            T("mmd_seek", Access.Capture, "写真モードでMMDの時刻を指定する(カメラVMDも追従)。", a => { Window.MmdSeek(a.Num("seconds")); Window.ApiRefresh(); return Ok("移動しました"); },
                N("seconds", "秒", 0, 3600, true)),
            T("mmd_update_settings", Access.Capture, "MMDのリターゲット設定を変える。", a =>
            {
                var actor = ActorOf(a);
                Edit("mmd-settings", () =>
                {
                    var s = actor.mmd;
                    s.ikMode = a.Has("ik") ? Array.IndexOf(new[] { "auto", "on", "off" }, a.Str("ik")) : s.ikMode;
                    s.rootMotion = a.Flag("rootMotion", s.rootMotion);
                    s.footLock = a.Flag("footLock", s.footLock);
                    s.ground = a.Flag("ground", s.ground);
                    s.armAvoid = a.Flag("armAvoid", s.armAvoid);
                    s.armSpread = a.Num("armSpread", s.armSpread);
                    s.motionScale = a.Num("motionScale", s.motionScale);
                    s.height = a.Num("height", s.height);
                    s.morphStrength = a.Num("morphStrength", s.morphStrength);
                    actor.mirror = a.Flag("mirror", actor.mirror);
                });
                return new ToolResult { data = JObject.Parse(JsonUtility.ToJson(actor.mmd)) };
            }, Actor, S("ik", "足IK", false, "auto", "on", "off"), B("rootMotion", "移動"), B("footLock", "接地の固定"), B("ground", "床より下げない"), B("armAvoid", "腕のめり込み回避"),
                B("mirror", "左右反転"), N("armSpread", "腕を開く(度)", -15, 30), N("motionScale", "移動量の倍率", 0.3, 2), N("height", "高さ補正m", -0.5, 0.5), N("morphStrength", "表情の強さ", 0, 1.5)),
            T("mmd_camera_settings", Access.Capture, "VMDカメラの補正(元データは変えない)。", a =>
            {
                var c = Window.MmdCameraSettings;
                c.enabled = a.Flag("enabled", c.enabled);
                c.height = a.Num("height", c.height);
                c.distance = a.Num("distance", c.distance);
                c.fov = a.Num("fov", c.fov);
                c.smoothing = a.Num("smoothing", c.smoothing);
                c.offsetSeconds = a.Num("offsetSeconds", c.offsetSeconds);
                if (a.Has("offset")) c.offset = a.Vec("offset");
                if (a.Has("targetOffset")) c.targetOffset = a.Vec("targetOffset");
                if (a.Has("original")) c.mode = a.Flag("original") ? MmdCameraMode.Original : MmdCameraMode.Adjusted;
                Window.MmdSeek(a.Num("seconds", 0));
                return new ToolResult { data = JObject.Parse(JsonUtility.ToJson(c)) };
            }, B("enabled", "VMDカメラを使う"), B("original", "true で原作どおり(高さ・距離・画角などの補正を使わない)"), N("height", "高さm", -2, 2), N("distance", "距離の倍率", 0.2, 5), N("fov", "画角の倍率", 0.3, 3),
                N("smoothing", "平滑化(秒)", 0, 2), N("offsetSeconds", "開始のずれ", -600, 600), V("offset", "全体のずらし"), V("targetOffset", "注視点のずらし"), N("seconds", "確認する時刻", 0, 3600)),
            T("mmd_get_mapping", Access.Read, "モーションのモーフがどのBlendShapeに対応するか。未対応は targets が空。", a =>
            {
                var rig = RigOf(a);
                var actor = ActorOf(a);
                if (actor.poseId != MmdPlayer.PoseId) throw new ToolError("no_motion", "MMDモーションが読み込まれていません。");
                var morphs = MmdPlayer.Motions(actor.clipPath, actor.mmd).SelectMany(m => m.morphs.Keys).Distinct();
                return Listed(a, MmdMorph.Resolve(rig, morphs, MmdMapping.Load(rig.Source.name)), e => e.morph,
                    e => new { e.morph, targets = e.targets.Select(t => new { t.shape, t.weight }), e.add, e.priority });
            }, new[] { Actor }.Concat(Paging).ToArray()),
            T("mmd_set_mapping", Access.Edit, "モーフ1つの対応先を指定して保存する(アバターごと)。shapes は「名前:重み」をカンマ区切り。空で対応なし。", a =>
            {
                var rig = RigOf(a);
                var map = MmdMapping.Load(rig.Source.name);
                var morph = a.Str("morph");
                var available = MmdMorph.AllShapes(rig);
                var entry = new MorphEntry { morph = morph, add = a.Flag("add", true), priority = a.Int("priority") };
                foreach (var item in a.Str("shapes", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var at = item.LastIndexOf(':');
                    var weight = 1f;
                    var shape = item.Trim();
                    if (at > 0 && float.TryParse(item.Substring(at + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var w))
                    { weight = Mathf.Clamp(w, 0, 2); shape = item.Substring(0, at).Trim(); }
                    if (!available.Contains(shape)) throw new ToolError("not_found", "そのBlendShapeはありません: " + shape);
                    entry.targets.Add(new MorphTarget { shape = shape, weight = weight });
                }
                map.morphs.RemoveAll(e => e.morph == morph);
                map.morphs.Add(entry);
                map.Save(rig.Source.name);
                Window.ApiRefresh();
                return Ok("保存しました");
            }, Actor, S("morph", "MMDのモーフ名", true), S("shapes", "例: eye_smile:1,mouth_smile:0.5"), B("add", "他の指定に加算する"), I("priority", "大きいほど後に適用", -100, 100)),
            T("mmd_build_video", Access.Capture, "読み込んだモーション・カメラ・表情・音声から動画プロジェクトを作る。", a =>
            {
                var message = Window.MmdBuildVideo();
                if (!message.StartsWith("MMD動画")) throw new ToolError("no_motion", message);
                return Ok(message);
            }).Destructive(),
        };
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor.SceneManagement;

namespace Ymi.PhotoStudio
{
    /// <summary>
    /// 撮影用のPreview Sceneを映すSceneView。視点操作、ショートカット、ハンドルはUnity標準のまま使う。
    /// ここでの視点は撮影カメラとは別で、ギズモは撮影画像に写らない。
    /// </summary>
    public sealed class PhotoSceneView : SceneView
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly PropertyInfo CustomScene = typeof(SceneView).GetProperty("customScene", Any);
        static readonly PropertyInfo CullingMask = typeof(SceneView).GetProperty("overrideSceneCullingMask", Any);
        static readonly List<PhotoSceneView> Views = new List<PhotoSceneView>();

        public static bool IsOpen => Views.Count > 0;
        public static new void RepaintAll() { foreach (var v in Views) v.Repaint(); }

        /// <summary>bone は HumanBodyBones。-1 は人物全体。actor が -1 なら撮影カメラ。</summary>
        public struct Pick
        {
            public int actor, bone;
            public Pick(int actor, int bone) { this.actor = actor; this.bone = bone; }
        }

        public readonly List<Pick> Selected = new List<Pick>();
        [SerializeField] public bool showBones = true, xray = true, showNames, showPreview = true;

        static readonly HumanBodyBones[] EditBones =
        {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Neck, HumanBodyBones.Head,
            HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
        };

        StudioWindow studio;
        Vector2 dragStart;
        bool boxing;

        [MenuItem("Tools/Ymi Studio/編集ビュー")]
        public static PhotoSceneView Open()
        {
            var view = Views.FirstOrDefault();
            if (view == null)
            {
                view = CreateWindow<PhotoSceneView>();
                view.minSize = new Vector2(480, 400);
                view.LookAt(new Vector3(0, 1f, 0), Quaternion.Euler(5, 180, 0), 1.6f, false, true);
            }
            view.titleContent = new GUIContent("撮影 編集ビュー");
            view.Show();
            view.Focus();
            return view;
        }

        StudioWindow Studio => studio != null ? studio : studio = StudioWindow.Open();

        public override void OnEnable()
        {
            base.OnEnable();
            Views.Add(this);
            duringSceneGui += Draw;
        }

        public override void OnDisable()
        {
            duringSceneGui -= Draw;
            Views.Remove(this);
            CustomScene?.SetValue(this, default(Scene));
            base.OnDisable();
        }

        protected override void OnGUI()
        {
            Bind();
            // 開いているシーンの選択物に出る標準ギズモは、この画面では隠す(誤って動かさないため)
            var hidden = Tools.hidden;
            Tools.hidden = true;
            try { base.OnGUI(); }
            finally { Tools.hidden = hidden; }
        }

        void Bind()
        {
            if (Event.current.type == EventType.Layout) Studio.Prepare();
            var scene = Studio.Session?.PreviewScene ?? default;
            CustomScene.SetValue(this, scene);
            if (scene.IsValid()) CullingMask?.SetValue(this, EditorSceneManager.GetSceneCullingMask(scene));
        }

        // ---------------- 描画と操作 ----------------

        void Draw(SceneView view)
        {
            if (view != this) return;
            var session = Studio.Session;
            if (session == null) return;
            if (session.Rigs.Count == 0)
            {
                Handles.BeginGUI();
                GUI.Label(new Rect(12, 12, 420, 40), "撮影ウィンドウでアバターを選んでください。", EditorStyles.helpBox);
                Handles.EndGUI();
                return;
            }
            Selected.RemoveAll(p => p.actor >= session.Rigs.Count);
            var e = Event.current;
            Commands(e);
            DrawCamera(session);
            var target = DrawTargets(session);
            // Shift/Ctrlでの追加・解除は、ギズモ(Ctrl中はスナップ操作になる)より先に扱う
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && (e.shift || EditorGUI.actionKey) && target != null)
            {
                Select(target, e);
                e.Use();
            }
            DrawGizmos(session);
            Picking(e, session, target);
            Overlay(session);
        }

        Transform BoneOf(Pick p) => Studio.Session.Rigs[p.actor].Bone((HumanBodyBones)p.bone);

        public Vector3 PointOf(Pick p)
        {
            var session = Studio.Session;
            if (p.actor < 0) return Studio.Shot.camera.free ? Studio.Shot.camera.position : session.Camera.transform.position;
            if (p.bone < 0) return Studio.Shot.actors[p.actor].position;
            return BoneOf(p).position;
        }

        /// <summary>画面上で選べる点を描き、マウスに最も近いものを返す。</summary>
        Pick? DrawTargets(StudioSession session)
        {
            Pick? nearest = null;
            var best = 11f;
            var mouse = Event.current.mousePosition;
            var zTest = Handles.zTest;
            Handles.zTest = xray ? UnityEngine.Rendering.CompareFunction.Always : UnityEngine.Rendering.CompareFunction.LessEqual;
            for (int a = 0; a < session.Rigs.Count; a++)
            {
                var color = a == 0 ? new Color(0.3f, 0.85f, 1f) : new Color(1f, 0.55f, 0.75f);
                var list = new List<int> { -1 };
                if (showBones) list.AddRange(EditBones.Select(b => (int)b));
                foreach (var b in list)
                {
                    var pick = new Pick(a, b);
                    if (b >= 0 && BoneOf(pick) == null) continue;
                    var point = PointOf(pick);
                    var selected = Selected.Contains(pick);
                    var distance = Vector2.Distance(HandleUtility.WorldToGUIPoint(point), mouse);
                    // 人物全体の点は足の点と重なりやすいので、少し優先する
                    var score = b < 0 ? distance - 7 : distance;
                    if (distance < 14 && score < best) { best = score; nearest = pick; }
                    Handles.color = selected ? Handles.selectedColor : distance < 11 ? Handles.preselectionColor : color;
                    var size = HandleUtility.GetHandleSize(point) * (b < 0 ? 0.11f : 0.055f);
                    if (b < 0) Handles.DrawWireDisc(point, Vector3.up, size * 1.6f);
                    Handles.SphereHandleCap(0, point, Quaternion.identity, size * (selected ? 1.4f : 1), EventType.Repaint);
                    if (b >= 0 && (showNames || selected)) Handles.Label(point, "  " + ((HumanBodyBones)b));
                    if (b < 0) Handles.Label(point + Vector3.down * size, $"  Avatar {(char)('A' + a)}");
                }
            }
            var camera = session.Camera.transform.position;
            if (Vector2.Distance(HandleUtility.WorldToGUIPoint(camera), mouse) < 14) nearest = new Pick(-1, -1);
            Handles.zTest = zTest;
            if (Event.current.type == EventType.MouseMove) Repaint();
            return nearest;
        }

        void DrawCamera(StudioSession session)
        {
            var cam = session.Camera;
            var t = cam.transform;
            var distance = Mathf.Max(0.3f, Vector3.Dot(session.CameraTarget - t.position, t.forward));
            var h = distance * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * 0.5f);
            var w = h * cam.aspect;
            var c = t.position + t.forward * distance;
            var corners = new[] { c + t.up * h - t.right * w, c + t.up * h + t.right * w, c - t.up * h + t.right * w, c - t.up * h - t.right * w };
            Handles.color = Selected.Any(p => p.actor < 0) ? Handles.selectedColor : new Color(1, 1, 1, 0.55f);
            for (int i = 0; i < 4; i++)
            {
                Handles.DrawLine(t.position, corners[i]);
                Handles.DrawLine(corners[i], corners[(i + 1) % 4]);
            }
            Handles.CubeHandleCap(0, t.position, t.rotation, HandleUtility.GetHandleSize(t.position) * 0.12f, EventType.Repaint);
            Handles.Label(t.position, "  撮影カメラ" + (Studio.Shot.camera.locked ? " (ロック中)" : ""));
        }

        // ---------------- ギズモ ----------------

        Vector3 Pivot()
        {
            if (Tools.pivotMode == PivotMode.Pivot) return PointOf(Selected[Selected.Count - 1]);
            var sum = Vector3.zero;
            foreach (var p in Selected) sum += PointOf(p);
            return sum / Selected.Count;
        }

        Quaternion Orientation()
        {
            if (Tools.pivotRotation == PivotRotation.Global) return Tools.handleRotation;
            var p = Selected[Selected.Count - 1];
            if (p.actor < 0) return Studio.Session.Camera.transform.rotation;
            return p.bone < 0 ? Quaternion.Euler(0, Studio.Shot.actors[p.actor].yaw, 0) : BoneOf(p).rotation;
        }

        Quaternion rotationStart, rotationNow;

        void DrawGizmos(StudioSession session)
        {
            if (Selected.Count == 0) return;
            var tool = Tools.current;
            if (tool == Tool.View || tool == Tool.None) return;
            var pivot = Pivot();
            var orientation = Orientation();
            if (GUIUtility.hotControl == 0) { rotationStart = orientation; rotationNow = orientation; }

            if (tool == Tool.Move || tool == Tool.Transform || tool == Tool.Rect)
            {
                EditorGUI.BeginChangeCheck();
                var next = Handles.PositionHandle(pivot, Tools.pivotRotation == PivotRotation.Global ? Quaternion.identity : orientation);
                if (EditorGUI.EndChangeCheck())
                {
                    Move(next - pivot);
                    Handles.Label(next, $"   {next.x:0.000}, {next.y:0.000}, {next.z:0.000}");
                }
            }
            if (tool == Tool.Rotate || tool == Tool.Transform)
            {
                EditorGUI.BeginChangeCheck();
                var next = Handles.RotationHandle(rotationNow, pivot);
                if (EditorGUI.EndChangeCheck())
                {
                    Rotate(next * Quaternion.Inverse(rotationNow), pivot);
                    rotationNow = next;
                }
                if (GUIUtility.hotControl != 0)
                    Handles.Label(pivot, $"   {Quaternion.Angle(rotationStart, rotationNow):0.0}°");
            }
            if (tool == Tool.Scale && Selected.Any(p => p.actor >= 0))
            {
                var first = Selected.First(p => p.actor >= 0);
                var scale = Studio.Shot.actors[first.actor].scale;
                EditorGUI.BeginChangeCheck();
                var next = Handles.ScaleValueHandle(scale, pivot, Quaternion.identity, HandleUtility.GetHandleSize(pivot) * 1.4f, Handles.CubeHandleCap, EditorSnapSettings.scale);
                if (EditorGUI.EndChangeCheck()) Scale(next / Mathf.Max(0.01f, scale));
                Handles.Label(pivot, $"   大きさ ×{scale:0.00}");
            }
        }

        public void Move(Vector3 delta)
        {
            var picks = Selected.ToList();
            Studio.Edit("sv-move", () =>
            {
                var state = Studio.Shot;
                foreach (var p in picks)
                {
                    if (p.actor < 0) { MoveCamera(delta, Quaternion.identity); continue; }
                    var actor = state.actors[p.actor];
                    // 同じ人物の全体を選んでいるときは、部位は一緒に動くので重ねて動かさない
                    if (p.bone >= 0 && picks.Contains(new Pick(p.actor, -1))) continue;
                    if (p.bone < 0) { actor.position += delta; continue; }
                    var local = Quaternion.Inverse(Quaternion.Euler(0, actor.yaw, 0)) * delta / Mathf.Max(0.2f, actor.scale);
                    switch ((HumanBodyBones)p.bone)
                    {
                        case HumanBodyBones.LeftHand: actor.handLeftOffset += local; break;
                        case HumanBodyBones.RightHand: actor.handRightOffset += local; break;
                        case HumanBodyBones.LeftFoot: actor.footLeftOffset += local; break;
                        case HumanBodyBones.RightFoot: actor.footRightOffset += local; break;
                        default: ShowNotification(new GUIContent("移動できる部位は手と足です。他の部位は回転(E)で調整します。")); break;
                    }
                }
            });
        }

        public void Rotate(Quaternion delta, Vector3 pivot)
        {
            var picks = Selected.ToList();
            var points = picks.Select(PointOf).ToList();
            Studio.Edit("sv-rotate", () =>
            {
                var state = Studio.Shot;
                for (int i = 0; i < picks.Count; i++)
                {
                    var p = picks[i];
                    if (p.actor < 0) { MoveCamera(Vector3.zero, delta); continue; }
                    var actor = state.actors[p.actor];
                    if (p.bone >= 0 && picks.Contains(new Pick(p.actor, -1))) continue;
                    var holder = Quaternion.Euler(0, actor.yaw, 0);
                    if (p.bone < 0)
                    {
                        // 人物は立ったまま向きだけ変える。複数なら中心の周りを回る
                        var yaw = Mathf.DeltaAngle(0, (delta * holder * Quaternion.Inverse(holder)).eulerAngles.y);
                        actor.yaw = Mathf.DeltaAngle(0, actor.yaw + yaw);
                        actor.position = pivot + Quaternion.Euler(0, yaw, 0) * (points[i] - pivot);
                        continue;
                    }
                    var local = Quaternion.Inverse(holder) * delta * holder;
                    var offset = actor.boneOffsets.FirstOrDefault(o => o.bone == p.bone);
                    if (offset == null) actor.boneOffsets.Add(offset = new BoneOffset { bone = p.bone });
                    offset.euler = (local * Quaternion.Euler(offset.euler)).eulerAngles;
                }
            });
        }

        public void Scale(float ratio)
        {
            var actors = Selected.Where(p => p.actor >= 0).Select(p => p.actor).Distinct().ToList();
            Studio.Edit("sv-scale", () =>
            {
                foreach (var a in actors) Studio.Shot.actors[a].scale = Mathf.Clamp(Studio.Shot.actors[a].scale * ratio, 0.2f, 3f);
            });
        }

        /// <summary>撮影カメラを自由配置へ切り替える(現在の位置から始める)。</summary>
        void MakeFree()
        {
            var c = Studio.Shot.camera;
            if (c.free) return;
            var t = Studio.Session.Camera.transform;
            c.free = true; c.position = t.position; c.euler = t.eulerAngles;
        }

        void MoveCamera(Vector3 delta, Quaternion rotation)
        {
            var c = Studio.Shot.camera;
            if (c.locked) return;
            MakeFree();
            c.position += delta;
            c.euler = (rotation * Quaternion.Euler(c.euler)).eulerAngles;
        }

        public void ViewToCamera()
        {
            var c = Studio.Shot.camera;
            if (c.locked) { ShowNotification(new GUIContent("撮影カメラはロックされています。")); return; }
            Studio.Edit("sv-view-to-camera", () =>
            {
                c.free = true;
                c.position = camera.transform.position;
                c.euler = camera.transform.eulerAngles;
                // 画角も近づける(縦の画角から焦点距離を逆算)
                var aspect = Studio.Session.Camera.aspect;
                c.focalLength = Mathf.Clamp((aspect < 1 ? 18f : 12f) / Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f), 18, 200);
                var distance = Mathf.Max(0.2f, cameraDistance);
                var half = Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f);
                var wanted = Mathf.Tan(Framing.VerticalFov(c.focalLength, aspect) * Mathf.Deg2Rad * 0.5f);
                // 画角に差があるときは、写る範囲が同じになるように前後させる
                c.position += camera.transform.forward * distance * (1 - half / wanted);
            });
        }

        public void CameraToView()
        {
            var t = Studio.Session.Camera.transform;
            var distance = Mathf.Max(0.3f, Vector3.Dot(Studio.Session.CameraTarget - t.position, t.forward));
            LookAt(t.position + t.forward * distance, t.rotation, distance * Mathf.Sin(cameraSettings.fieldOfView * Mathf.Deg2Rad * 0.5f), false);
        }

        public void FrameSelection()
        {
            var session = Studio.Session;
            var picks = Selected.Count > 0 ? Selected : Enumerable.Range(0, session.Rigs.Count).Select(i => new Pick(i, -1)).ToList();
            var bounds = new Bounds();
            var first = true;
            foreach (var p in picks)
            {
                Bounds b;
                if (p.actor >= 0 && p.bone < 0)
                {
                    var rig = session.Rigs[p.actor];
                    var head = rig.Bone(HumanBodyBones.Head).position;
                    b = new Bounds(Studio.Shot.actors[p.actor].position, Vector3.zero);
                    b.Encapsulate(head + Vector3.up * rig.HeadUnit);
                }
                else b = new Bounds(PointOf(p), Vector3.one * 0.3f);
                if (first) { bounds = b; first = false; }
                else bounds.Encapsulate(b);
            }
            Frame(bounds, false);
        }

        // ---------------- 選択 ----------------

        void Select(Pick? pick, Event e)
        {
            if (pick == null) { if (!e.shift && !EditorGUI.actionKey) Selected.Clear(); return; }
            var p = pick.Value;
            if (EditorGUI.actionKey) { if (!Selected.Remove(p)) Selected.Add(p); }
            else if (e.shift) { Selected.Remove(p); Selected.Add(p); }
            else { Selected.Clear(); Selected.Add(p); }
            if (p.actor >= 0) Studio.SelectedActor = p.actor;
        }

        void Picking(Event e, StudioSession session, Pick? nearest)
        {
            var id = GUIUtility.GetControlID(FocusType.Passive);
            // 開いているシーンのオブジェクトを標準の選択で掴まないようにする
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
            if (e.alt || Tools.viewToolActive) return;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && HandleUtility.nearestControl == id:
                    GUIUtility.hotControl = id;
                    dragStart = e.mousePosition;
                    boxing = false;
                    if (nearest != null)
                    {
                        Select(nearest, e);
                        if (e.clickCount == 2) FrameSelection();
                    }
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    boxing = boxing || (e.mousePosition - dragStart).magnitude > 6;
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id && e.button == 0:
                    GUIUtility.hotControl = 0;
                    var rect = Rect.MinMaxRect(Mathf.Min(dragStart.x, e.mousePosition.x), Mathf.Min(dragStart.y, e.mousePosition.y),
                        Mathf.Max(dragStart.x, e.mousePosition.x), Mathf.Max(dragStart.y, e.mousePosition.y));
                    if (boxing) BoxSelect(rect, e.shift || EditorGUI.actionKey);
                    else if (nearest == null) Select(PickBody(session, e.mousePosition), e);
                    boxing = false;
                    e.Use();
                    break;
                case EventType.Repaint when boxing && GUIUtility.hotControl == id:
                    Handles.BeginGUI();
                    EditorGUI.DrawRect(Rect.MinMaxRect(Mathf.Min(dragStart.x, e.mousePosition.x), Mathf.Min(dragStart.y, e.mousePosition.y),
                        Mathf.Max(dragStart.x, e.mousePosition.x), Mathf.Max(dragStart.y, e.mousePosition.y)), new Color(0.3f, 0.6f, 1f, 0.2f));
                    Handles.EndGUI();
                    break;
            }
        }

        /// <summary>点を外してクリックしたときは、体の範囲で人物を選ぶ。</summary>
        Pick? PickBody(StudioSession session, Vector2 mouse)
        {
            var ray = HandleUtility.GUIPointToWorldRay(mouse);
            Pick? found = null;
            var best = float.MaxValue;
            for (int a = 0; a < session.Rigs.Count; a++)
            {
                var rig = session.Rigs[a];
                var head = rig.Bone(HumanBodyBones.Head).position;
                var bottom = Studio.Shot.actors[a].position;
                var bounds = new Bounds((head + bottom) * 0.5f, new Vector3(rig.HeadUnit * 2.5f, head.y - bottom.y + rig.HeadUnit * 2f, rig.HeadUnit * 2.5f));
                if (bounds.IntersectRay(ray, out var distance) && distance < best) { best = distance; found = new Pick(a, -1); }
            }
            return found;
        }

        public void BoxSelect(Rect rect, bool add)
        {
            if (!add) Selected.Clear();
            var session = Studio.Session;
            for (int a = 0; a < session.Rigs.Count; a++)
            {
                var bones = showBones ? EditBones.Select(b => new Pick(a, (int)b)).Where(p => BoneOf(p) != null) : Enumerable.Empty<Pick>();
                var inside = bones.Where(p => rect.Contains(HandleUtility.WorldToGUIPoint(PointOf(p)))).ToList();
                // 体全体を囲んだら人物として選ぶ
                var whole = rect.Contains(HandleUtility.WorldToGUIPoint(PointOf(new Pick(a, -1)))) &&
                            rect.Contains(HandleUtility.WorldToGUIPoint(session.Rigs[a].Bone(HumanBodyBones.Head).position));
                foreach (var p in whole ? new List<Pick> { new Pick(a, -1) } : inside)
                    if (!Selected.Contains(p)) Selected.Add(p);
            }
        }

        // ---------------- コマンドとキー ----------------

        /// <summary>F や Delete などは利用者の Shortcut Manager の割り当てが「コマンド」として届くので、それを受ける。</summary>
        void Commands(Event e)
        {
            // Esc は Shortcut Manager に登録できないので直接受ける(文字入力中は受けない)
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && !EditorGUIUtility.editingTextField && GUIUtility.hotControl == 0)
            {
                Selected.Clear();
                e.Use();
                Repaint();
                return;
            }
            if (e.type != EventType.ValidateCommand && e.type != EventType.ExecuteCommand) return;
            var run = e.type == EventType.ExecuteCommand;
            switch (e.commandName)
            {
                case "FrameSelected":
                case "FrameSelectedWithLock":
                    if (run) FrameSelection();
                    break;
                case "Delete":
                case "SoftDelete":
                    if (run) ResetSelected();
                    break;
                case "Duplicate":
                    if (run) DuplicateActor();
                    break;
                case "SelectAll":
                    if (run) { Selected.Clear(); for (int i = 0; i < Studio.Session.Rigs.Count; i++) Selected.Add(new Pick(i, -1)); }
                    break;
                case "Copy":
                case "Cut":
                case "Paste":
                    break;   // 開いているシーンへは渡さない
                default: return;
            }
            e.Use();
        }

        /// <summary>Delete: 選択した部位の手直しを取り消す。撮影用の設定だけを変え、何も削除しない。</summary>
        public void ResetSelected()
        {
            var picks = Selected.ToList();
            if (picks.Count == 0) return;
            Studio.Edit("sv-reset", () =>
            {
                foreach (var p in picks)
                {
                    if (p.actor < 0) { if (!Studio.Shot.camera.locked) Studio.Shot.camera.free = false; continue; }
                    var actor = Studio.Shot.actors[p.actor];
                    if (p.bone < 0) { actor.scale = 1; actor.boneOffsets.Clear(); actor.handLeftOffset = actor.handRightOffset = actor.footLeftOffset = actor.footRightOffset = Vector3.zero; continue; }
                    actor.boneOffsets.RemoveAll(o => o.bone == p.bone);
                    if (p.bone == (int)HumanBodyBones.LeftHand) actor.handLeftOffset = Vector3.zero;
                    if (p.bone == (int)HumanBodyBones.RightHand) actor.handRightOffset = Vector3.zero;
                    if (p.bone == (int)HumanBodyBones.LeftFoot) actor.footLeftOffset = Vector3.zero;
                    if (p.bone == (int)HumanBodyBones.RightFoot) actor.footRightOffset = Vector3.zero;
                }
            });
        }

        /// <summary>Duplicate: 撮影用にもう1人を置く(元のオブジェクトは複製しない)。</summary>
        public void DuplicateActor()
        {
            if (Studio.ActorCount != 1) { ShowNotification(new GUIContent("撮影できるのは2人までです。")); return; }
            Studio.DuplicateFirstActor();
        }

        [Shortcut("Ymi Photo Studio/Scene Undo", typeof(PhotoSceneView), KeyCode.Z, ShortcutModifiers.Action)]
        static void UndoShortcut(ShortcutArguments a) => (a.context as PhotoSceneView)?.Studio.Undo();
        [Shortcut("Ymi Photo Studio/Scene Redo", typeof(PhotoSceneView), KeyCode.Y, ShortcutModifiers.Action)]
        static void RedoShortcut(ShortcutArguments a) => (a.context as PhotoSceneView)?.Studio.Redo();
        [Shortcut("Ymi Photo Studio/Scene Shoot", typeof(PhotoSceneView), KeyCode.F12)]
        static void ShootShortcut(ShortcutArguments a) => (a.context as PhotoSceneView)?.Studio.Shoot();

        // ---------------- 画面上のボタンと撮影プレビュー ----------------

        void Overlay(StudioSession session)
        {
            Handles.BeginGUI();
            var width = position.width;
            GUILayout.BeginArea(new Rect(52, 4, width - 170, 44));
            GUILayout.BeginHorizontal();
            var c = Studio.Shot.camera;
            if (GUILayout.Button(new GUIContent("視点→撮影カメラ", "いま見ている視点を撮影カメラにする"), EditorStyles.miniButton)) ViewToCamera();
            if (GUILayout.Button(new GUIContent("撮影カメラの視点へ", "編集の視点を撮影カメラの位置にする"), EditorStyles.miniButton)) CameraToView();
            if (GUILayout.Button(new GUIContent("自動構図", "撮影カメラを構図の自動計算に戻す"), EditorStyles.miniButton) && !c.locked) Studio.Edit("sv-auto", () => c.free = false);
            var locked = GUILayout.Toggle(c.locked, "ロック", EditorStyles.miniButton);
            if (locked != c.locked) Studio.Edit("sv-lock", () => c.locked = locked);
            if (GUILayout.Button("カメラ保存", EditorStyles.miniButton)) SaveSlot();
            if (GUILayout.Button("呼び出し ▾", EditorStyles.miniButton)) SlotMenu();
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            showBones = GUILayout.Toggle(showBones, "ボーン", EditorStyles.miniButton);
            xray = GUILayout.Toggle(xray, "透過表示", EditorStyles.miniButton);
            showNames = GUILayout.Toggle(showNames, "名前", EditorStyles.miniButton);
            showPreview = GUILayout.Toggle(showPreview, "撮影プレビュー", EditorStyles.miniButton);
            if (GUILayout.Button("● 撮影", EditorStyles.miniButton)) EditorApplication.delayCall += () => Studio.Shoot();
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            var texture = Studio.PreviewTexture;
            if (showPreview && texture != null)
            {
                var aspect = texture.width / (float)texture.height;
                var h = Mathf.Min(position.height * 0.34f, 320);
                var w = Mathf.Min(h * aspect, width * 0.42f);
                h = w / aspect;
                var rect = new Rect(width - w - 8, position.height - h - 30, w, h);
                EditorGUI.DrawRect(new Rect(rect.x - 2, rect.y - 18, rect.width + 4, rect.height + 20), new Color(0, 0, 0, 0.8f));
                GUI.Label(new Rect(rect.x, rect.y - 18, rect.width, 16), c.free ? "撮影カメラ(自由)" : "撮影カメラ(自動構図)", EditorStyles.whiteMiniLabel);
                GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, false);
            }
            Handles.EndGUI();
        }

        public void SaveSlot()
        {
            Studio.Edit("sv-camera-save", () => Studio.Shot.cameras.Add(new CameraSlot
            {
                name = "カメラ " + (Studio.Shot.cameras.Count + 1),
                json = JsonUtility.ToJson(Studio.Shot.camera),
            }));
        }

        public void LoadSlot(int index) =>
            Studio.Edit("sv-camera-load", () => Studio.Shot.camera = JsonUtility.FromJson<CameraState>(Studio.Shot.cameras[index].json));

        void SlotMenu()
        {
            var menu = new GenericMenu();
            var slots = Studio.Shot.cameras;
            for (int i = 0; i < slots.Count; i++)
            {
                var index = i;
                menu.AddItem(new GUIContent(slots[i].name), false, () => LoadSlot(index));
                menu.AddItem(new GUIContent("削除/" + slots[i].name), false, () => Studio.Edit("sv-camera-delete", () => Studio.Shot.cameras.RemoveAt(index)));
            }
            if (slots.Count == 0) menu.AddDisabledItem(new GUIContent("保存したカメラはありません"));
            menu.ShowAsContext();
        }
    }
}

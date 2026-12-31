using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ymi.PhotoStudio
{
    /// <summary>撮影スタジオ本体。画面の組み立て、プレビュー、操作、Undo。</summary>
    public sealed partial class StudioWindow : EditorWindow
    {
        static readonly (string id, string name)[] Tabs =
        {
            ("studio", "スタジオ"), ("mmd", "MMD"), ("duo", "2人"), ("pose", "ポーズ"), ("expression", "表情"), ("hand", "手"), ("camera", "カメラ"),
            ("lighting", "照明"), ("background", "背景"), ("props", "小物"), ("effects", "効果"), ("outfit", "衣装"),
            ("shadow", "影"), ("shader", "質感"), ("physbone", "揺れ物"), ("collider", "当たり"), ("wind", "風"), ("timeline", "物理再生"),
            ("gallery", "ギャラリー"),
        };

        [Serializable]
        class ProjectFile { public ShotState state; public List<string> sources = new List<string>(); }

        [SerializeField] List<GameObject> avatars = new List<GameObject>();
        [SerializeField] string stateJson = "";
        [SerializeField] string tab = "studio";
        [SerializeField] ExportSettings export = new ExportSettings();
        [SerializeField] int actorIndex;
        [SerializeField] string lastPreset = "custom";

        StudioSession session;
        readonly List<string> undo = new List<string>(), redo = new List<string>();
        string committed = "", lastEditKey = "";
        double lastEditTime;

        RenderTexture preview;
        VisualElement previewHost, overlay, detailRoot;
        Image previewImage;
        Label status, hint;
        ScrollView detail;
        ObjectField avatarField, secondField;
        DropdownField sizeField;
        bool draftPending, hqPending, compare, handles, maximizedPreview;
        double lastDraw, hqAt;
        [SerializeField] bool gThirds = true, gCenter, gGolden, gDiagonal, gSafe, gCircle;

        ShotState State => session.State;
        ActorState Actor => State.actors[Mathf.Clamp(actorIndex, 0, State.actors.Count - 1)];
        AvatarRig Rig => session.Rigs.Count > 0 ? session.Rigs[Mathf.Clamp(actorIndex, 0, session.Rigs.Count - 1)] : null;

        [MenuItem("Tools/Ymi Studio/Studio")]
        public static StudioWindow Open()
        {
            var w = GetWindow<StudioWindow>();
            w.titleContent = new GUIContent("Ymi Studio");
            w.minSize = new Vector2(900, 600);
            w.Show();
            return w;
        }

        [NonSerialized] bool dropRegistered;

        void OnEnable()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            session = new StudioSession();
            if (!string.IsNullOrEmpty(stateJson)) JsonUtility.FromJsonOverwrite(stateJson, session.State);
            committed = JsonUtility.ToJson(session.State);
            EditorApplication.update += Tick;
        }

        void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            DisposeVideo();
            DisconnectAll();
            EditorApplication.update -= Tick;
            if (session != null) stateJson = JsonUtility.ToJson(session.State);
            ReleasePreview();
            DisposeThumbnails();
            session?.Dispose();
            session = null;
        }

        void ReleasePreview()
        {
            if (preview != null) RenderTexture.ReleaseTemporary(preview);
            preview = null;
        }

        // ---------------- 画面 ----------------

        void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            root.AddToClassList("root");
            if (!dropRegistered) { dropRegistered = true; RegisterMmdDrop(root); }
            var script = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
            var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(Path.GetDirectoryName(script).Replace('\\', '/') + "/studio.uss");
            if (sheet != null) root.styleSheets.Add(sheet);
            if (videoMode) { BuildVideoGUI(root); return; }

            root.Add(BuildToolbar());

            var body = new VisualElement();
            body.AddToClassList("body");
            root.Add(body);

            var tabs = new VisualElement();
            tabs.AddToClassList("tabs");
            foreach (var (id, name) in Tabs)
            {
                var b = new Button(() => SelectTab(id)) { text = name, name = "tab-" + id };
                b.AddToClassList("tab");
                tabs.Add(b);
            }
            body.Add(tabs);

            var horizontal = new TwoPaneSplitView(1, 320, TwoPaneSplitViewOrientation.Horizontal) { viewDataKey = "yps-h" };
            horizontal.AddToClassList("grow");
            body.Add(horizontal);

            var vertical = new TwoPaneSplitView(1, 190, TwoPaneSplitViewOrientation.Vertical) { viewDataKey = "yps-v" };
            vertical.Add(BuildPreview());
            vertical.Add(BuildStrip());
            horizontal.Add(vertical);

            detailRoot = new VisualElement();
            detailRoot.AddToClassList("detail");
            detail = new ScrollView();
            detail.AddToClassList("grow");
            detailRoot.Add(detail);
            horizontal.Add(detailRoot);

            root.RegisterCallback<DragUpdatedEvent>(_ =>
            {
                if (DragAndDrop.objectReferences.OfType<GameObject>().Any() || DragAndDrop.paths.Length > 0)
                    DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            });
            root.RegisterCallback<DragPerformEvent>(OnDrop);

            SelectTab(tab);
            RequestRender();
        }

        VisualElement BuildToolbar()
        {
            var bar = new VisualElement();
            bar.AddToClassList("toolbar");

            avatarField = new ObjectField("アバター") { objectType = typeof(GameObject), allowSceneObjects = true };
            avatarField.AddToClassList("avatar-field");
            avatarField.value = avatars.Count > 0 ? avatars[0] : null;
            avatarField.RegisterValueChangedCallback(e => SetAvatar(0, e.newValue as GameObject));
            bar.Add(avatarField);

            secondField = new ObjectField("2人目") { objectType = typeof(GameObject), allowSceneObjects = true };
            secondField.AddToClassList("avatar-field");
            secondField.value = avatars.Count > 1 ? avatars[1] : null;
            secondField.RegisterValueChangedCallback(e => SetAvatar(1, e.newValue as GameObject));
            bar.Add(secondField);

            Controls.Button(bar, "動画", () => SetVideoMode(true), "今の状態から動画を作る(写真の設定は残ります)");
            Controls.Button(bar, "保存", SaveProjectDialog, "撮影セットをプロジェクトファイルに保存 (Ctrl+S)");
            Controls.Button(bar, "読込", LoadProjectDialog, "撮影セットを読み込む");
            Controls.Button(bar, "↶", Undo, "元に戻す (Ctrl+Z)");
            Controls.Button(bar, "↷", Redo, "やり直す (Ctrl+Y)");
            Controls.Button(bar, "編集ビュー", () => PhotoSceneView.Open(), "UnityのSceneViewと同じ操作で配置・ポーズ・撮影カメラを調整");
            Controls.Button(bar, "EXメニュー", () => ExMenuWindow.Open(), "Play Modeで衣装やギミックをExpressions Menuから操作");
            Controls.Button(bar, "リセット", ResetAll, "設定を初期状態に戻す(アバター本体は変わりません)");

            var names = PhotoExport.Sizes.Select(s => s.name).ToList();
            names.Add("カスタム");
            sizeField = new DropdownField(names, SizeIndex());
            sizeField.AddToClassList("size-field");
            sizeField.RegisterValueChangedCallback(_ =>
            {
                if (sizeField.index < 0 || sizeField.index >= PhotoExport.Sizes.Length) { SelectTab("studio"); return; }
                export.width = PhotoExport.Sizes[sizeField.index].w;
                export.height = PhotoExport.Sizes[sizeField.index].h;
                Layout();
                RequestRender();
                if (tab == "studio") RebuildDetail();
            });
            bar.Add(sizeField);

            var shoot = Controls.Button(bar, "● 撮影", () => Shoot(), "現在の設定で保存 (F12)");
            shoot.AddToClassList("shoot");
            return bar;
        }

        int SizeIndex()
        {
            var i = Array.FindIndex(PhotoExport.Sizes, s => s.w == export.width && s.h == export.height);
            return i < 0 ? PhotoExport.Sizes.Length : i;
        }

        VisualElement BuildPreview()
        {
            var area = new VisualElement();
            area.AddToClassList("preview-area");

            var bar = new VisualElement();
            bar.AddToClassList("preview-bar");
            Controls.Toggle(bar, "三分割", gThirds, v => { gThirds = v; overlay.MarkDirtyRepaint(); });
            Controls.Toggle(bar, "中央", gCenter, v => { gCenter = v; overlay.MarkDirtyRepaint(); });
            Controls.Toggle(bar, "黄金比", gGolden, v => { gGolden = v; overlay.MarkDirtyRepaint(); });
            Controls.Toggle(bar, "対角", gDiagonal, v => { gDiagonal = v; overlay.MarkDirtyRepaint(); });
            Controls.Toggle(bar, "安全枠", gSafe, v => { gSafe = v; overlay.MarkDirtyRepaint(); });
            Controls.Toggle(bar, "丸アイコン", gCircle, v => { gCircle = v; overlay.MarkDirtyRepaint(); });
            Controls.Toggle(bar, "ハンドル", handles, v => { handles = v; overlay.MarkDirtyRepaint(); },
                "手・足・頭の丸をドラッグしてポーズを調整");
            Controls.Toggle(bar, "効果なし比較", compare, v => { compare = v; RequestRender(); }, "フィルターと効果を外した状態を表示");
            Controls.Button(bar, "最大化", ToggleMaximize, "左右と下のパネルを隠す/戻す");
            area.Add(bar);

            previewHost = new VisualElement { focusable = true };
            previewHost.AddToClassList("preview-host");
            previewImage = new Image { scaleMode = ScaleMode.StretchToFill };
            previewImage.AddToClassList("preview-image");
            previewHost.Add(previewImage);
            overlay = new VisualElement();
            overlay.AddToClassList("overlay");
            overlay.generateVisualContent += DrawOverlay;
            previewHost.Add(overlay);
            hint = new Label("アバターをここへドラッグ&ドロップするか、上の「アバター」欄で選んでください。\nHierarchyで選択中なら下のボタンでも読み込めます。");
            hint.AddToClassList("hint");
            previewHost.Add(hint);
            var pick = new Button(UseSelection) { text = "選択中のアバターを使う", name = "use-selection" };
            pick.style.position = Position.Absolute;
            pick.style.alignSelf = Align.Center;
            pick.style.top = Length.Percent(56);
            previewHost.Add(pick);
            previewHost.RegisterCallback<GeometryChangedEvent>(_ => { Layout(); RequestRender(); });
            previewHost.RegisterCallback<PointerDownEvent>(OnPointerDown);
            previewHost.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            previewHost.RegisterCallback<PointerUpEvent>(OnPointerUp);
            previewHost.RegisterCallback<WheelEvent>(OnWheel);
            area.Add(previewHost);

            status = new Label("左ドラッグ: 回り込み / 右・中ドラッグ: 移動 / ホイール: ズーム / Shift+ホイール: 焦点距離 / ダブルクリック: 構図に戻す");
            status.AddToClassList("status");
            area.Add(status);
            return area;
        }

        void ToggleMaximize()
        {
            maximizedPreview = !maximizedPreview;
            var display = maximizedPreview ? DisplayStyle.None : DisplayStyle.Flex;
            rootVisualElement.Q(className: "tabs").style.display = display;
            var splits = rootVisualElement.Query<TwoPaneSplitView>().ToList();
            foreach (var s in splits)
                if (maximizedPreview) s.CollapseChild(1);
                else s.UnCollapse();
        }

        void Layout()
        {
            if (previewHost == null) return;
            var box = previewHost.contentRect;
            if (float.IsNaN(box.width) || box.width < 10 || box.height < 10) return;
            var aspect = export.width / (float)export.height;
            var w = box.width - 8; var h = w / aspect;
            if (h > box.height - 8) { h = box.height - 8; w = h * aspect; }
            foreach (var e in new VisualElement[] { previewImage, overlay })
            {
                e.style.left = (box.width - w) / 2; e.style.top = (box.height - h) / 2;
                e.style.width = w; e.style.height = h;
                e.style.right = StyleKeyword.Auto; e.style.bottom = StyleKeyword.Auto;
            }
        }

        // ---------------- 描画 ----------------

        public void RequestRender()
        {
            session?.MarkDirty();
            draftPending = true;
            PhotoSceneView.RepaintAll();
        }

        void Tick()
        {
            if (session != null && videoMode) { TickRuntime(); return; }
            if (session == null || previewImage == null) return;
            var now = EditorApplication.timeSinceStartup;
            if (draftPending && now - lastDraw > 0.03)
            {
                draftPending = false;
                Draw(false);
                hqPending = true;
                hqAt = now + 0.35;
            }
            else if (hqPending && now > hqAt)
            {
                hqPending = false;
                Draw(true);
            }
            else if (!draftPending && !hqPending && !playing) ProcessThumbnail();
            TickTimeline();
            TickRuntime();
        }

        void Draw(bool highQuality)
        {
            lastDraw = EditorApplication.timeSinceStartup;
            var has = avatars.Any(a => a != null);
            hint.style.display = has ? DisplayStyle.None : DisplayStyle.Flex;
            previewHost.Q("use-selection").style.display = has ? DisplayStyle.None : DisplayStyle.Flex;
            if (!has) { previewImage.image = null; ReleasePreview(); return; }

            var size = previewImage.layout.size * EditorGUIUtility.pixelsPerPoint * (highQuality ? 1f : 0.7f);
            if (float.IsNaN(size.x) || size.x < 16) return;
            var scale = Mathf.Min(1f, 1600f / Mathf.Max(size.x, size.y));
            var post = State.post;
            try
            {
                SyncSources();
                session.ShowOriginalLook = compareLook;
                if (compare) State.post = new PostState { bloom = 0, vignette = 0, sharpen = 0, dof = 0, autoExposure = post.autoExposure };
                var next = session.Render(Mathf.RoundToInt(size.x * scale), Mathf.RoundToInt(size.y * scale), export.mode, highQuality);
                ReleasePreview();
                preview = next;
                previewImage.image = preview;
                previewImage.MarkDirtyRepaint();
                overlay.MarkDirtyRepaint();
                if (session.Warnings.Count > 0) status.tooltip = string.Join("\n", session.Warnings);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                SetStatus("描画に失敗しました: " + e.Message);
            }
            finally { State.post = post; session.ShowOriginalLook = false; }
        }

        void SyncSources()
        {
            var wanted = avatars.Select((a, i) => RuntimeOf(i)?.Template ?? a).Where(a => a != null).ToList();
            if (wanted.SequenceEqual(session.Sources.Where(s => s != null))) return;
            var state = session.State.Clone();
            session.Sources.Clear();
            for (int i = 0; i < wanted.Count; i++) session.SetActor(i, wanted[i]);
            if (state.actors.Count >= wanted.Count) session.State = state;
            session.MarkDirty();
        }

        /// <summary>パネルがアバターの中身を読む前に、複製を現在の状態に合わせる。</summary>
        void EnsureRig()
        {
            if (session == null || !avatars.Any(a => a != null)) return;
            try
            {
                SyncSources();
                session.Apply(export.width / (float)export.height);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                SetStatus("アバターを読み込めませんでした: " + e.Message);
            }
        }

        void SetStatus(string text) { if (status != null) status.text = text; }

        void DrawOverlay(MeshGenerationContext ctx)
        {
            var r = overlay.contentRect;
            if (r.width < 10 || preview == null) return;
            var p = ctx.painter2D;
            p.lineWidth = 1;
            p.strokeColor = new Color(1, 1, 1, 0.4f);
            void Line(float x0, float y0, float x1, float y1)
            {
                p.BeginPath();
                p.MoveTo(new Vector2(x0 * r.width, y0 * r.height));
                p.LineTo(new Vector2(x1 * r.width, y1 * r.height));
                p.Stroke();
            }
            if (gThirds) { Line(1 / 3f, 0, 1 / 3f, 1); Line(2 / 3f, 0, 2 / 3f, 1); Line(0, 1 / 3f, 1, 1 / 3f); Line(0, 2 / 3f, 1, 2 / 3f); }
            if (gCenter) { Line(0.5f, 0, 0.5f, 1); Line(0, 0.5f, 1, 0.5f); }
            if (gGolden) { Line(0.382f, 0, 0.382f, 1); Line(0.618f, 0, 0.618f, 1); Line(0, 0.382f, 1, 0.382f); Line(0, 0.618f, 1, 0.618f); }
            if (gDiagonal) { Line(0, 0, 1, 1); Line(1, 0, 0, 1); }
            if (gSafe) { Line(0.05f, 0.05f, 0.95f, 0.05f); Line(0.95f, 0.05f, 0.95f, 0.95f); Line(0.95f, 0.95f, 0.05f, 0.95f); Line(0.05f, 0.95f, 0.05f, 0.05f); }
            if (gCircle)
            {
                p.BeginPath();
                p.Arc(r.size * 0.5f, Mathf.Min(r.width, r.height) * 0.5f, 0, 360);
                p.Stroke();
            }
            DrawPhysicsOverlay(p);
            if (!handles || Rig == null) return;
            p.lineWidth = 2;
            foreach (var h in Handles)
            {
                var point = Project(h.bone);
                if (point == null) continue;
                p.strokeColor = h.color;
                p.BeginPath();
                p.Arc(point.Value, 9, 0, 360);
                p.Stroke();
            }
        }

        // ---------------- 操作 ----------------

        static readonly (HumanBodyBones bone, Color color)[] Handles =
        {
            (HumanBodyBones.LeftHand, new Color(0.3f, 0.8f, 1f)), (HumanBodyBones.RightHand, new Color(1f, 0.5f, 0.6f)),
            (HumanBodyBones.LeftFoot, new Color(0.3f, 0.8f, 1f)), (HumanBodyBones.RightFoot, new Color(1f, 0.5f, 0.6f)),
            (HumanBodyBones.Head, new Color(1f, 0.85f, 0.3f)),
        };

        Vector2? Project(HumanBodyBones bone)
        {
            var t = Rig?.Bone(bone);
            if (t == null || session.Camera == null) return null;
            var v = session.Camera.WorldToViewportPoint(t.position);
            return v.z <= 0 ? (Vector2?)null : new Vector2(v.x * overlay.contentRect.width, (1 - v.y) * overlay.contentRect.height);
        }

        int dragButton = -1, dragHandle = -1;
        Vector2 dragLast;

        void OnPointerDown(PointerDownEvent e)
        {
            if (preview == null || e.target is Button) return;
            previewHost.Focus();
            if (e.clickCount == 2 && e.button == 0)
            {
                Edit("camera-reset", () => Framing.ApplyPreset(State.camera, State.camera.framing));
                RebuildDetail();
                return;
            }
            dragButton = e.button;
            dragLast = e.position;
            dragHandle = -1;
            if (handles && e.button == 0)
            {
                var local = overlay.WorldToLocal(e.position);
                for (int i = 0; i < Handles.Length; i++)
                {
                    var p = Project(Handles[i].bone);
                    if (p != null && Vector2.Distance(p.Value, local) < 14) { dragHandle = i; break; }
                }
            }
            if (dragHandle < 0 && e.button == 0 && PickPhysics(overlay.WorldToLocal(e.position))) dragButton = 3;
            previewHost.CapturePointer(e.pointerId);
        }

        void OnPointerMove(PointerMoveEvent e)
        {
            if (dragButton < 0 || !previewHost.HasPointerCapture(e.pointerId)) return;
            var delta = (Vector2)e.position - dragLast;
            dragLast = e.position;
            var height = Mathf.Max(1, overlay.contentRect.height);
            if (dragHandle >= 0) { DragHandle(Handles[dragHandle].bone, delta / height); return; }
            if (dragButton == 3) { DragPhysics(delta / height); return; }
            if (State.camera.locked) return;
            if (State.camera.free) { DragFreeCamera(delta, height, e.ctrlKey, dragButton); return; }
            Edit("camera-drag", () =>
            {
                var c = State.camera;
                if (e.ctrlKey) c.roll = Mathf.Clamp(c.roll + delta.x * 0.2f, -90, 90);
                else if (dragButton == 0)
                {
                    c.yaw = Mathf.Repeat(c.yaw - delta.x * 0.35f + 180, 360) - 180;
                    c.pitch = Mathf.Clamp(c.pitch + delta.y * 0.25f, -60, 75);
                }
                else c.pan += new Vector2(-delta.x, delta.y) / height;
            });
        }

        void OnPointerUp(PointerUpEvent e)
        {
            if (dragButton < 0) return;
            var moved = dragButton >= 0;
            dragButton = dragHandle = -1;
            previewHost.ReleasePointer(e.pointerId);
            lastEditKey = "";
            if (moved && (tab == "camera" || tab == "pose" || tab == "physbone" || tab == "collider")) RebuildDetail();
        }

        void OnWheel(WheelEvent e)
        {
            if (preview == null || State.camera.locked) return;
            if (State.camera.free && !e.shiftKey)
            {
                // 自由カメラのホイールは前後移動
                var step = -(Mathf.Abs(e.delta.y) > Mathf.Abs(e.delta.x) ? e.delta.y : e.delta.x) * 0.05f;
                Edit("camera-wheel", () => State.camera.position += Quaternion.Euler(State.camera.euler) * Vector3.forward * step);
                e.StopPropagation();
                return;
            }
            // Shift併用時は横スクロールとして届く
            var d = Mathf.Abs(e.delta.y) > Mathf.Abs(e.delta.x) ? e.delta.y : e.delta.x;
            Edit("camera-wheel", () =>
            {
                var c = State.camera;
                if (e.shiftKey) c.focalLength = Mathf.Clamp(c.focalLength * (1 - d * 0.02f), 18, 200);
                else c.zoom = Mathf.Clamp(c.zoom * (1 - d * 0.02f), 0.2f, 6f);
            });
            if (tab == "camera") RebuildDetail();
            e.StopPropagation();
        }

        void DragHandle(HumanBodyBones bone, Vector2 delta)
        {
            var cam = session.Camera;
            var t = Rig?.Bone(bone);
            if (cam == null || t == null) return;
            var distance = Vector3.Dot(t.position - cam.transform.position, cam.transform.forward);
            var unit = cam.orthographic ? cam.orthographicSize * 2 : 2 * distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var move = (cam.transform.right * delta.x - cam.transform.up * delta.y) * unit;
            Edit("handle-" + bone, () =>
            {
                var a = Actor;
                switch (bone)
                {
                    case HumanBodyBones.LeftHand: a.handLeftOffset += move; break;
                    case HumanBodyBones.RightHand: a.handRightOffset += move; break;
                    case HumanBodyBones.LeftFoot: a.footLeftOffset += move; break;
                    case HumanBodyBones.RightFoot: a.footRightOffset += move; break;
                    case HumanBodyBones.Head:
                        a.headYaw = Mathf.Clamp(a.headYaw - delta.x * 120, -60, 60);
                        a.headPitch = Mathf.Clamp(a.headPitch + delta.y * 120, -45, 45);
                        break;
                }
            });
            if ((bone != HumanBodyBones.Head) && (Actor.poseId == "user" || Actor.poseId == "clip"))
                SetStatus("保存ポーズとAnimationClipでは手足ハンドルは使えません。ポーズタブのボーン回転を使ってください。");
        }

        void OnDrop(DragPerformEvent e)
        {
            DragAndDrop.AcceptDrag();
            var go = DragAndDrop.objectReferences.OfType<GameObject>().FirstOrDefault();
            if (go != null)
            {
                var root = go.GetComponentInParent<Animator>(true);
                var target = root != null ? root.gameObject : go;
                var second = avatars.Count > 0 && avatars[0] != null && e.shiftKey;
                (second ? secondField : avatarField).value = target;
                return;
            }
            var path = DragAndDrop.paths.FirstOrDefault();
            if (path == null) return;
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg") UseImage(Path.GetFullPath(path));
            else if (ext == ".json")
            {
                var preset = UserStore.Import(path);
                SetStatus(preset != null ? $"プリセット「{preset.name}」を取り込みました。" : "プリセットを読めませんでした。");
                RebuildStrip();
            }
        }

        void UseImage(string path)
        {
            Edit("image", () => { State.background = new BackgroundState { id = "image", imagePath = path }; });
            SelectTab("background");
        }

        void UseSelection()
        {
            var go = Selection.activeGameObject;
            var animator = go != null ? go.GetComponentInParent<Animator>(true) : null;
            if (animator == null) { SetStatus("HierarchyかProjectでアバターを選択してください。"); return; }
            avatarField.value = animator.gameObject;
        }

        [SerializeField] List<GameObject> lookOwners = new List<GameObject>();

        public void SetAvatar(int index, GameObject go)
        {
            if (go != null)
            {
                var error = AvatarRig.Validate(go);
                if (error != null)
                {
                    SetStatus(error);
                    (index == 0 ? avatarField : secondField)?.SetValueWithoutNotify(index < avatars.Count ? avatars[index] : null);
                    return;
                }
            }
            if (index < avatars.Count && avatars[index] != go) DisconnectAll();
            while (avatars.Count <= index) avatars.Add(null);
            // 別のアバターに差し替えたら、前のアバター固有の調整(固定した形・部位ごとの質感)は持ち越さない
            while (lookOwners.Count <= index) lookOwners.Add(null);
            var owner = avatars[index] != null ? avatars[index] : lookOwners[index];
            if (go != null && owner != null && owner != go && index < State.actors.Count)
                Edit("avatar-swap", () => { var a = State.actors[index]; a.parts.Clear(); a.physics.chains.Clear(); a.physics.disabledColliders.Clear(); PartLocks.ForgetAvatar(a); });
            if (go != null) lookOwners[index] = go;
            avatars[index] = go;
            // 空いた枠は詰める(1人目を外したら2人目の設定ごと繰り上げる)
            for (int i = avatars.Count - 1; i >= 0; i--)
                if (avatars[i] == null)
                {
                    if (i < avatars.Count - 1 && i < State.actors.Count && State.actors.Count > 1)
                    {
                        State.actors.RemoveAt(i);
                        if (i < lookOwners.Count) lookOwners.RemoveAt(i);
                    }
                    avatars.RemoveAt(i);
                }
            if (index == 1 && go != null && State.actors.Count < 2)
                State.actors.Add(new ActorState { position = new Vector3(0.28f, 0, 0) });
            if (avatars.Count < 2)
            {
                if (State.actors.Count > 1) State.actors.RemoveRange(1, State.actors.Count - 1);
                if (lookOwners.Count > 1) lookOwners.RemoveRange(1, lookOwners.Count - 1);
                State.actors[0].position = Vector3.zero;
                actorIndex = 0;
            }
            else if (index == 1 && State.actors[0].position == Vector3.zero) State.actors[0].position = new Vector3(-0.28f, 0, 0);
            actorIndex = Mathf.Clamp(actorIndex, 0, Mathf.Max(0, avatars.Count - 1));
            committed = stateJson = JsonUtility.ToJson(State);
            avatarField?.SetValueWithoutNotify(avatars.Count > 0 ? avatars[0] : null);
            secondField?.SetValueWithoutNotify(avatars.Count > 1 ? avatars[1] : null);
            InvalidateThumbnails();
            RequestRender();
            RebuildDetail();
            RebuildStrip();
        }

        // ---------------- Undo ----------------

        /// <summary>状態の変更はすべてここを通す。同じ操作が続く間は1回のUndoにまとめる。</summary>
        public void Edit(string key, Action change)
        {
            var now = EditorApplication.timeSinceStartup;
            if (key != lastEditKey || now - lastEditTime > 0.8)
            {
                undo.Add(committed);
                if (undo.Count > 100) undo.RemoveAt(0);
                redo.Clear();
            }
            lastEditKey = key;
            lastEditTime = now;
            change();
            StudioSession.NormalizeActors(State, avatars.Count(a => a != null));
            committed = JsonUtility.ToJson(State);
            stateJson = committed;
            RequestRender();
        }

        public bool CanUndo => undo.Count > 0;
        public bool CanRedo => redo.Count > 0;
        public void Undo() => Step(undo, redo);
        public void Redo() => Step(redo, undo);

        void Step(List<string> from, List<string> to)
        {
            if (from.Count == 0) return;
            playing = false;    // 再生中のままだと次のフレームで上書きされる
            to.Add(committed);
            committed = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            session.State = JsonUtility.FromJson<ShotState>(committed);
            StudioSession.NormalizeActors(State, avatars.Count(a => a != null));
            stateJson = committed;
            lastEditKey = "";
            PushExParameters();
            RequestRender();
            RebuildDetail();
        }

        void ResetAll()
        {
            Edit("reset-all", () =>
            {
                var count = Mathf.Max(1, avatars.Count);
                var fresh = new ShotState();
                if (count > 1)
                {
                    fresh.actors[0].position = new Vector3(-0.28f, 0, 0);
                    fresh.actors.Add(new ActorState { position = new Vector3(0.28f, 0, 0) });
                }
                session.State = fresh;
            });
            PushExParameters();   // 実行中のアバターも初期値へ戻す
            lastPreset = "custom";
            RebuildDetail();
        }

        void DragFreeCamera(Vector2 delta, float height, bool roll, int button) => Edit("camera-drag", () =>
        {
            var c = State.camera;
            var target = session.CameraTarget;
            var rotation = Quaternion.Euler(c.euler);
            var distance = Mathf.Max(0.2f, Vector3.Distance(c.position, target));
            if (roll) c.euler.z += delta.x * 0.2f;
            else if (button == 0)
            {
                var next = Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0, c.euler.x) + delta.y * 0.25f, -85, 85), c.euler.y + delta.x * 0.35f, c.euler.z);
                c.position = target + next * Quaternion.Inverse(rotation) * (c.position - target);
                c.euler = next.eulerAngles;
            }
            else c.position += rotation * new Vector3(-delta.x, delta.y, 0) / height * distance * 0.5f;
        });

        public RenderTexture PreviewTexture => preview;
        public void DuplicateFirstActor()
        {
            if (avatars.Count > 0 && avatars[0] != null) SetAvatar(1, avatars[0]);
            if (secondField != null) secondField.SetValueWithoutNotify(avatars.Count > 1 ? avatars[1] : null);
        }
        public StudioSession Session => session;
        public int SelectedActor { get => actorIndex; set { if (actorIndex == value) return; actorIndex = value; RebuildDetail(); } }
        public void Prepare() => EnsureRig();
        public void Rebuild() => RebuildDetail();

        [Shortcut("Ymi Photo Studio/Undo", typeof(StudioWindow), KeyCode.Z, ShortcutModifiers.Action)]
        static void UndoShortcut(ShortcutArguments a) { var w = a.context as StudioWindow; if (w == null) return; if (w.videoMode) w.video?.Undo(); else w.Undo(); }
        [Shortcut("Ymi Photo Studio/Redo", typeof(StudioWindow), KeyCode.Y, ShortcutModifiers.Action)]
        static void RedoShortcut(ShortcutArguments a) { var w = a.context as StudioWindow; if (w == null) return; if (w.videoMode) w.video?.Redo(); else w.Redo(); }
        [Shortcut("Ymi Photo Studio/Save", typeof(StudioWindow), KeyCode.S, ShortcutModifiers.Action)]
        static void SaveShortcut(ShortcutArguments a) { var w = a.context as StudioWindow; if (w == null) return; if (w.videoMode) w.video?.Save(); else w.SaveProjectDialog(); }
        [Shortcut("Ymi Photo Studio/Shoot", typeof(StudioWindow), KeyCode.F12)]
        static void ShootShortcut(ShortcutArguments a) => (a.context as StudioWindow)?.Shoot();

        // ---------------- プロジェクト保存 ----------------

        static string ProjectFolder => Path.Combine(UserStore.Root, "projects");

        void SaveProjectDialog()
        {
            Directory.CreateDirectory(ProjectFolder);
            var path = EditorUtility.SaveFilePanel("撮影セットを保存", ProjectFolder, "shot", "json");
            if (!string.IsNullOrEmpty(path)) SaveProject(path);
        }

        void LoadProjectDialog()
        {
            var path = EditorUtility.OpenFilePanel("撮影セットを読み込む", ProjectFolder, "json");
            if (!string.IsNullOrEmpty(path)) LoadProject(path);
        }

        public void SaveProject(string path)
        {
            var file = new ProjectFile { state = State };
            foreach (var a in avatars.Where(a => a != null)) file.sources.Add(GlobalObjectId.GetGlobalObjectIdSlow(a).ToString());
            File.WriteAllText(path, JsonUtility.ToJson(file, true));
            SetStatus("保存しました: " + path);
        }

        public bool LoadProject(string path)
        {
            ProjectFile file = null;
            try { file = JsonUtility.FromJson<ProjectFile>(File.ReadAllText(path)); }
            catch (Exception e) { Debug.LogWarning("[Ymi Photo Studio] " + e.Message); }
            if (file?.state == null || file.state.actors.Count == 0) { SetStatus("読み込めないファイルです。"); return false; }

            var found = new List<GameObject>();
            foreach (var s in file.sources)
                if (GlobalObjectId.TryParse(s, out var id) && GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) is GameObject go)
                    found.Add(go);
            if (found.Count > 0) { avatars = found; lookOwners = new List<GameObject>(found); }
            DisconnectAll();
            Edit("load", () => session.State = file.state);
            actorIndex = 0;
            avatarField?.SetValueWithoutNotify(avatars.Count > 0 ? avatars[0] : null);
            secondField?.SetValueWithoutNotify(avatars.Count > 1 ? avatars[1] : null);
            InvalidateThumbnails();
            RebuildDetail();
            RebuildStrip();
            SetStatus(found.Count < file.sources.Count ? "読み込みました(一部のアバターは見つかりません)。" : "読み込みました。");
            return true;
        }

        // ---------------- 撮影 ----------------

        public string Shoot(bool quiet = false)
        {
            if (!avatars.Any(a => a != null)) { SetStatus("先にアバターを選んでください。"); return null; }
            try
            {
                SyncSources();
                var name = avatars.First(a => a != null).name;
                var path = PhotoExport.NextPath(export, name, lastPreset, DateTime.Now);
                session.MarkDirty();
                session.Save(path, export.width, export.height, export.mode, export.jpgQuality);
                if (!quiet)
                {
                    SetStatus($"保存しました: {path}");
                    ShowNotification(new GUIContent("撮影しました"), 1.2);
                }
                RequestRender();
                if (tab == "gallery") RebuildStrip();
                return path;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                SetStatus("撮影に失敗しました: " + e.Message);
                return null;
            }
        }
    }
}

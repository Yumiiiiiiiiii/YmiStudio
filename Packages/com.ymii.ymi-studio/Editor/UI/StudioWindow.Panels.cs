using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ymi.PhotoStudio
{
    /// <summary>右側の詳細パネル。</summary>
    public sealed partial class StudioWindow
    {
        string presetName = "";
        string autoTheme = "かわいい";
        readonly HashSet<string> locks = new HashSet<string>();
        string shapeSearch = "";
        int editBone = (int)HumanBodyBones.Head;
        int editFinger = (int)HumanBodyBones.RightIndexProximal;
        string blendTarget = "hands_front";
        float blendAmount = 0.5f;
        static string poseClipboard = "";

        public void SelectTab(string id)
        {
            tab = id;
            foreach (var (t, _) in Tabs) rootVisualElement.Q<Button>("tab-" + t)?.EnableInClassList("selected", t == id);
            if (detail == null) return;
            detail.scrollOffset = Vector2.zero;
            searchField.SetValueWithoutNotify("");
            categoryField.SetValueWithoutNotify(All);
            RebuildDetail();
            RebuildStrip();
        }

        void RebuildDetail()
        {
            if (detail == null) return;
            if (tab == "expression" || tab == "outfit") EnsureRig();
            var offset = detail.scrollOffset;
            detail.Clear();
            var p = detail.contentContainer;

            if (avatars.Count > 1 && (tab == "pose" || tab == "expression" || tab == "hand" || tab == "props" || tab == "outfit" || tab == "studio" || tab == "mmd" || tab == "shader" || tab == "physbone" || tab == "collider" || tab == "wind"))
                Controls.Dropdown(p, "編集する人", new[] { "0", "1" }, new[] { "1人目", "2人目" }, actorIndex.ToString(),
                    v => { actorIndex = int.Parse(v); RebuildDetail(); RebuildStrip(); overlay.MarkDirtyRepaint(); });

            switch (tab)
            {
                case "studio": StudioPanel(p); break;
                case "mmd": MmdPanel(p); break;
                case "duo": DuoPanel(p); break;
                case "pose": PosePanel(p); break;
                case "expression": ExpressionPanel(p); break;
                case "hand": HandPanel(p); break;
                case "camera": CameraPanel(p); break;
                case "lighting": LightingPanel(p); break;
                case "background": BackgroundPanel(p); break;
                case "props": PropsPanel(p); break;
                case "effects": EffectsPanel(p); break;
                case "outfit": OutfitPanel(p); break;
                case "gallery": GalleryPanel(p); break;
                case "shadow": ShadowPanel(p); break;
                case "shader": ShaderPanel(p); break;
                case "physbone": PhysBonePanel(p); break;
                case "collider": ColliderPanel(p); break;
                case "wind": WindPanel(p); break;
                case "timeline": TimelinePanel(p); break;
            }

            var kind = KindOfTab();
            if (kind != null) SavePresetRow(p, kind.Value);
            detail.schedule.Execute(() => detail.scrollOffset = offset);
        }

        void SavePresetRow(VisualElement p, PresetKind kind)
        {
            Controls.Header(p, "マイプリセットに保存");
            var name = new TextField("名前") { value = presetName };
            name.RegisterValueChangedCallback(e => presetName = e.newValue);
            p.Add(name);
            Controls.Button(p, "現在の設定を保存", () =>
            {
                if (string.IsNullOrWhiteSpace(presetName)) { SetStatus("名前を入力してください。"); return; }
                var state = State.Clone();
                if (actorIndex > 0 && state.actors.Count > actorIndex && kind != PresetKind.Set) state.actors[0] = state.actors[actorIndex];
                // 保存ポーズは体型に依存しないHumanoidの値として持つ
                if (kind == PresetKind.Pose && Rig != null && (state.actors[0].boneOffsets.Count > 0 || HasLimbOffsets(state.actors[0])))
                    SetStatus("手足の調整値も一緒に保存しました。");
                var specific = kind == PresetKind.Expression && (state.actors[0].shapes.Count > 0 || state.actors[0].expressionId.StartsWith("clip:"));
                var avatar = avatars.FirstOrDefault(a => a != null);
                UserStore.Write(new UserPreset { name = presetName.Trim(), kind = kind, state = state, avatar = specific && avatar != null ? avatar.name : "" });
                SetStatus($"「{presetName.Trim()}」を保存しました。");
                RebuildStrip();
            });
        }

        static bool HasLimbOffsets(ActorState a) =>
            a.handLeftOffset != Vector3.zero || a.handRightOffset != Vector3.zero || a.footLeftOffset != Vector3.zero || a.footRightOffset != Vector3.zero;

        // ---------------- スタジオ ----------------

        void StudioPanel(VisualElement p)
        {
            Controls.Header(p, "かんたん撮影");
            Controls.Note(p, "下の一覧からプリセットを選んで「撮影」を押すだけです。");

            Controls.Header(p, "おまかせ撮影");
            Controls.Dropdown(p, "テーマ", AutoShoot.Themes, AutoShoot.Themes, autoTheme, v => autoTheme = v);
            Controls.Note(p, "固定したい項目にチェックを入れると、候補を作っても変わりません。");
            var labels = new[] { "ポーズ", "表情", "背景", "照明", "カメラ", "フィルター" };
            var row = Controls.Row(p);
            for (int i = 0; i < AutoShoot.Parts.Length; i++)
            {
                var part = AutoShoot.Parts[i];
                var t = Controls.Toggle(row, labels[i], locks.Contains(part), v => { if (v) locks.Add(part); else locks.Remove(part); });
                t.style.width = 130;
            }
            Controls.Button(p, "候補を8つ作る", () =>
            {
                if (!avatars.Any(a => a != null)) { SetStatus("先にアバターを選んでください。"); return; }
                candidates = AutoShoot.Generate(State, autoTheme, locks, 8, Environment.TickCount);
                categoryField.SetValueWithoutNotify(All);
                searchField.SetValueWithoutNotify("");
                RebuildStrip();
                categoryField.value = "おまかせ";
                SetStatus("下の一覧に候補を表示しました。");
            });

            if (avatars.Count > 1)
            {
                Controls.Header(p, "2人の配置");
                var a = Actor;
                Controls.Slider(p, "左右 (m)", -1.5f, 1.5f, a.position.x, actorIndex == 0 ? -0.28f : 0.28f, v => Edit("pos-x", () => Actor.position.x = v));
                Controls.Slider(p, "前後 (m)", -1.5f, 1.5f, a.position.z, 0, v => Edit("pos-z", () => Actor.position.z = v));
                Controls.Slider(p, "向き", -180, 180, a.yaw, 0, v => Edit("pos-yaw", () => Actor.yaw = v));
                var duo = Controls.Row(p);
                Controls.Button(duo, "向かい合う", () => Duo("face"));
                Controls.Button(duo, "寄り添う", () => Duo("close"));
                Controls.Button(duo, "ハート", () => Duo("heart"));
                Controls.Button(duo, "一緒に座る", () => Duo("sit"));
            }

            Controls.Header(p, "書き出し");
            var width = new IntegerField("幅") { value = export.width, isDelayed = true };
            var height = new IntegerField("高さ") { value = export.height, isDelayed = true };
            void Size()
            {
                export.width = Mathf.Clamp(width.value, 64, StudioSession.MaxSize);
                export.height = Mathf.Clamp(height.value, 64, StudioSession.MaxSize);
                width.SetValueWithoutNotify(export.width);
                height.SetValueWithoutNotify(export.height);
                sizeField.SetValueWithoutNotify(sizeField.choices[SizeIndex()]);
                Layout();
                RequestRender();
            }
            width.RegisterValueChangedCallback(_ => Size());
            height.RegisterValueChangedCallback(_ => Size());
            p.Add(width);
            p.Add(height);
            Controls.Dropdown(p, "形式", new[] { "png", "jpg", "exr" }, new[] { "PNG", "JPEG", "EXR" }, export.format, v => export.format = v);
            Controls.Dropdown(p, "内容", Enum.GetNames(typeof(CaptureMode)),
                new[] { "通常", "透過(アバター+小物)", "アバターのみ", "背景のみ", "影のみ" }, export.mode.ToString(),
                v => { export.mode = (CaptureMode)Enum.Parse(typeof(CaptureMode), v); RequestRender(); });
            Controls.Slider(p, "JPEG品質", 50, 100, export.jpgQuality, 95, v => export.jpgQuality = Mathf.RoundToInt(v));
            var template = new TextField("ファイル名") { value = export.template, tooltip = "{date} {time} {avatar} {preset} {size} {n}" };
            template.RegisterValueChangedCallback(e => export.template = e.newValue);
            p.Add(template);
            Controls.Note(p, "保存先: " + PhotoExport.Folder(export));
            var folder = Controls.Row(p);
            Controls.Button(folder, "保存先を選ぶ", () =>
            {
                var path = EditorUtility.OpenFolderPanel("保存先", PhotoExport.Folder(export), "");
                if (string.IsNullOrEmpty(path)) return;
                export.folder = path;
                RebuildDetail();
            });
            Controls.Button(folder, "標準に戻す", () => { export.folder = ""; RebuildDetail(); });
            Controls.Button(p, "一括撮影(顔・バスト・全身)", () =>
            {
                var saved = State.camera;
                var count = 0;
                try
                {
                    foreach (var id in new[] { "face", "bust", "full" })
                    {
                        State.camera = JsonUtility.FromJson<CameraState>(JsonUtility.ToJson(saved));
                        Framing.ApplyPreset(State.camera, id);
                        if (Shoot(true) != null) count++;
                    }
                }
                finally { State.camera = saved; RequestRender(); }
                SetStatus($"{count}枚を保存しました。");
            });
        }

        void Duo(string kind)
        {
            Edit("duo-" + kind, () =>
            {
                while (State.actors.Count < 2) State.actors.Add(new ActorState());
                var l = State.actors[0];
                var r = State.actors[1];
                void Set(ActorState a, string pose, float x, float yaw, string expression, float headYaw, bool mirror)
                {
                    a.mirror = mirror;
                    ShotPresets.SetPose(a, pose);
                    a.position = new Vector3(x, 0, 0);
                    a.yaw = yaw;
                    a.expressionId = expression;
                    a.headYaw = headYaw;
                    a.headToCamera = kind == "face" ? 0 : 0.35f;
                    a.eyesToCamera = kind == "face" ? 0 : 1;
                }
                // 1人目は画面右側(アバターの左手側)に立つ
                switch (kind)
                {
                    case "face": Set(l, "hands_front", 0.32f, -80, "smile", 0, false); Set(r, "hands_front", -0.32f, 80, "smile", 0, false); break;
                    case "close": Set(l, "one_peace", 0.3f, -8, "big_smile", -8, false); Set(r, "one_peace", -0.3f, 8, "wink_l", 8, true); break;
                    case "heart": Set(l, "double_heart", 0.24f, -12, "smile", -6, false); Set(r, "double_heart", -0.24f, 12, "gentle", 6, true); break;
                    case "sit": Set(l, "chair_sit", 0.28f, -6, "gentle", -4, false); Set(r, "chair_sit", -0.28f, 6, "smile", 4, true); break;
                }
                Framing.ApplyPreset(State.camera, kind == "sit" ? "full" : "waist");
            });
            RebuildDetail();
        }

        // ---------------- ポーズ ----------------

        void PosePanel(VisualElement p)
        {
            var a = Actor;
            var pose = PoseLibrary.Get(a.poseId);
            Controls.Header(p, "現在: " + (a.poseId == "user" ? "カスタムポーズ" : a.poseId == "clip" ? "AnimationClip" : pose.name));
            Controls.Toggle(p, "左右反転", a.mirror, v => Edit("mirror", () => Actor.mirror = v));
            LockPanel(p);
            var row = Controls.Row(p);
            Controls.Button(row, "コピー", () =>
            {
                poseClipboard = JsonUtility.ToJson(Actor);
                SetStatus("ポーズをコピーしました。");
            });
            Controls.Button(row, "貼り付け", () =>
            {
                if (poseClipboard.Length == 0) return;
                Apply("paste-pose", () =>
                {
                    var src = JsonUtility.FromJson<ActorState>(poseClipboard);
                    new UserPreset { kind = PresetKind.Pose, state = new ShotState { actors = new List<ActorState> { src } } }
                        .ApplyTo(new ShotState { actors = new List<ActorState> { Actor } });
                    Actor.handLeft = src.handLeft;
                    Actor.handRight = src.handRight;
                });
            });
            Controls.Button(row, "全部戻す", () => Apply("pose-reset", () => ShotPresets.SetPose(Actor, "natural_stand")));
            var parts = Controls.Row(p);
            Controls.Button(parts, "腕を戻す", () => Apply("reset-arms", () => { Actor.handLeftOffset = Actor.handRightOffset = Vector3.zero; RemoveOffsets(HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightHand); }));
            Controls.Button(parts, "脚を戻す", () => Apply("reset-legs", () => { Actor.footLeftOffset = Actor.footRightOffset = Vector3.zero; RemoveOffsets(HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot); }));
            Controls.Button(parts, "体と頭を戻す", () => Apply("reset-body", () => { Actor.headYaw = Actor.headPitch = Actor.headRoll = 0; RemoveOffsets(HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Neck, HumanBodyBones.Head); }));

            Controls.Header(p, "顔の向きと視線");
            Controls.Slider(p, "顔をカメラへ", 0, 1, a.headToCamera, 0.35f, v => Edit("head-cam", () => Actor.headToCamera = v));
            Controls.Slider(p, "視線をカメラへ", 0, 1, a.eyesToCamera, 1, v => Edit("eye-cam", () => Actor.eyesToCamera = v));
            Controls.Slider(p, "顔 左右", -60, 60, a.headYaw, 0, v => Edit("head-yaw", () => Actor.headYaw = v));
            Controls.Slider(p, "顔 上下", -45, 45, a.headPitch, 0, v => Edit("head-pitch", () => Actor.headPitch = v));
            Controls.Slider(p, "首かしげ", -35, 35, a.headRoll, 0, v => Edit("head-roll", () => Actor.headRoll = v));
            Controls.Slider(p, "目線 左右", -9, 9, a.eyeYaw, 0, v => Edit("eye-yaw", () => Actor.eyeYaw = v));
            Controls.Slider(p, "目線 上下", -6, 6, a.eyePitch, 0, v => Edit("eye-pitch", () => Actor.eyePitch = v));

            Controls.Header(p, "手足の位置 (IK)");
            Controls.Note(p, "プレビュー上の「ハンドル」をオンにしてドラッグすることもできます。肘と膝の向きは下のボーン回転で調整します。");
            Offset(p, "左手", () => Actor.handLeftOffset, v => Actor.handLeftOffset = v);
            Offset(p, "右手", () => Actor.handRightOffset, v => Actor.handRightOffset = v);
            Offset(p, "左足", () => Actor.footLeftOffset, v => Actor.footLeftOffset = v);
            Offset(p, "右足", () => Actor.footRightOffset, v => Actor.footRightOffset = v);

            Controls.Header(p, "ボーン回転 (FK)");
            var bones = new[]
            {
                HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Neck, HumanBodyBones.Head,
                HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
                HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
                HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
            };
            var names = new[]
            {
                "腰", "背骨", "胸", "首", "頭", "左肩", "左上腕", "左前腕", "左手首", "右肩", "右上腕", "右前腕", "右手首",
                "左太もも", "左すね", "左足首", "右太もも", "右すね", "右足首",
            };
            BoneSliders(p, bones, names, () => editBone, v => editBone = v);

            Controls.Header(p, "ポーズのブレンド");
            Controls.Dropdown(p, "混ぜる相手", PoseLibrary.All.Select(x => x.id).ToList(), PoseLibrary.All.Select(x => x.name).ToList(),
                blendTarget, v => blendTarget = v);
            var amount = new Slider("割合", 0, 1) { value = blendAmount, showInputField = true };
            amount.RegisterValueChangedCallback(e => blendAmount = e.newValue);
            p.Add(amount);
            Controls.Button(p, "ブレンドする", () => Blend(blendTarget, blendAmount));

            Controls.Header(p, "AnimationClipから");
            var clip = new ObjectField("クリップ") { objectType = typeof(AnimationClip), allowSceneObjects = false };
            clip.value = a.poseId == "clip" ? AssetDatabase.LoadAssetAtPath<AnimationClip>(a.clipPath) : null;
            clip.RegisterValueChangedCallback(e =>
            {
                var c = e.newValue as AnimationClip;
                if (c == null) return;
                if (!c.isHumanMotion) SetStatus("Humanoidではないクリップは、同じ階層名のボーンにしか反映されません。");
                Apply("clip", () => { Actor.poseId = "clip"; Actor.clipPath = AssetDatabase.GetAssetPath(c); Actor.clipTime = 0; });
            });
            p.Add(clip);
            var current = a.poseId == "clip" ? AssetDatabase.LoadAssetAtPath<AnimationClip>(a.clipPath) : null;
            if (current != null)
                Controls.Slider(p, "時間 (秒)", 0, Mathf.Max(0.01f, current.length), a.clipTime, 0, v => Edit("clip-time", () => Actor.clipTime = v));
        }

        void Blend(string targetId, float amount)
        {
            if (Rig == null) return;
            session.MarkDirty();
            session.Apply(export.width / (float)export.height);
            var from = PoseSolver.Capture(Rig);
            var copy = JsonUtility.FromJson<ActorState>(JsonUtility.ToJson(Actor));
            ShotPresets.SetPose(copy, targetId);
            PoseSolver.Apply(Rig, copy, PoseLibrary.Get(targetId));
            var to = PoseSolver.Capture(Rig);
            var muscles = from.muscles.Select((m, i) => Mathf.Lerp(m, to.muscles[i], amount)).ToArray();
            Apply("blend", () =>
            {
                Actor.poseId = "user";
                Actor.userPose = new UserPose
                {
                    bodyPosition = Vector3.Lerp(from.bodyPosition, to.bodyPosition, amount),
                    bodyRotation = Quaternion.Slerp(from.bodyRotation, to.bodyRotation, amount),
                    muscles = muscles,
                };
                Actor.boneOffsets.Clear();
                Actor.handLeftOffset = Actor.handRightOffset = Actor.footLeftOffset = Actor.footRightOffset = Vector3.zero;
                Actor.handLeft = Actor.handRight = "";
            });
        }

        void Offset(VisualElement p, string label, Func<Vector3> get, Action<Vector3> set)
        {
            var fold = new Foldout { text = label, value = get() != Vector3.zero };
            p.Add(fold);
            var axes = new[] { "左右", "上下", "前後" };
            for (int i = 0; i < 3; i++)
            {
                var axis = i;
                Controls.Slider(fold, axes[axis], -0.5f, 0.5f, get()[axis], 0, v => Edit("ik-" + label + axis, () =>
                {
                    var value = get();
                    value[axis] = v;
                    set(value);
                }));
            }
        }

        void BoneSliders(VisualElement p, HumanBodyBones[] bones, string[] names, Func<int> get, Action<int> select)
        {
            var ids = bones.Select(b => ((int)b).ToString()).ToList();
            Controls.Dropdown(p, "ボーン", ids, names, get().ToString(), v => { select(int.Parse(v)); RebuildDetail(); });
            if (!ids.Contains(get().ToString())) select((int)bones[0]);
            var bone = get();
            var current = Actor.boneOffsets.FirstOrDefault(o => o.bone == bone)?.euler ?? Vector3.zero;
            var axes = new[] { "X (前後に倒す)", "Y (ひねる)", "Z (横に倒す)" };
            for (int i = 0; i < 3; i++)
            {
                var axis = i;
                Controls.Slider(p, axes[axis], -120, 120, current[axis], 0, v => Edit($"bone{bone}-{axis}", () =>
                {
                    var o = Actor.boneOffsets.FirstOrDefault(x => x.bone == bone);
                    if (o == null) Actor.boneOffsets.Add(o = new BoneOffset { bone = bone });
                    o.euler[axis] = v;
                    if (o.euler == Vector3.zero) Actor.boneOffsets.Remove(o);
                }));
            }
        }

        void RemoveOffsets(params HumanBodyBones[] bones) => Actor.boneOffsets.RemoveAll(o => bones.Contains((HumanBodyBones)o.bone));

        // ---------------- 手 ----------------

        void HandPanel(VisualElement p)
        {
            var a = Actor;
            var ids = new List<string> { "" };
            var names = new List<string> { "ポーズに合わせる" };
            ids.AddRange(HandPresets.All.Select(h => h.id));
            names.AddRange(HandPresets.All.Select(h => h.name));
            Controls.Header(p, "手の形");
            Controls.Dropdown(p, "左手", ids, names, a.handLeft, v => Edit("hand-l", () => Actor.handLeft = v));
            Controls.Dropdown(p, "右手", ids, names, a.handRight, v => Edit("hand-r", () => Actor.handRight = v));
            var row = Controls.Row(p);
            Controls.Button(row, "左→右へコピー", () => Apply("hand-copy", () => CopyHand(false)));
            Controls.Button(row, "右→左へコピー", () => Apply("hand-copy", () => CopyHand(true)));

            Controls.Header(p, "指ごと・関節ごとの調整");
            var bones = new List<HumanBodyBones>();
            var labels = new List<string>();
            var fingers = new[] { "Thumb", "Index", "Middle", "Ring", "Little" };
            var finger = new[] { "親指", "人差し指", "中指", "薬指", "小指" };
            var joints = new[] { ("Proximal", "根元"), ("Intermediate", "中間"), ("Distal", "先") };
            foreach (var (side, sideName) in new[] { ("Right", "右"), ("Left", "左") })
            {
                bones.Add((HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), side + "Hand"));
                labels.Add(sideName + " 手首");
                for (int f = 0; f < fingers.Length; f++)
                    foreach (var (joint, jointName) in joints)
                    {
                        bones.Add((HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), side + fingers[f] + joint));
                        labels.Add($"{sideName} {finger[f]} {jointName}");
                    }
            }
            BoneSliders(p, bones.ToArray(), labels.ToArray(), () => editFinger, v => editFinger = v);
            Controls.Button(p, "指の調整をすべて戻す", () => Apply("finger-reset", () => RemoveOffsets(bones.ToArray())));
        }

        void CopyHand(bool rightToLeft)
        {
            var a = Actor;
            if (rightToLeft) a.handLeft = a.handRight; else a.handRight = a.handLeft;
            var from = rightToLeft ? "Right" : "Left";
            var to = rightToLeft ? "Left" : "Right";
            var copies = new List<BoneOffset>();
            a.boneOffsets.RemoveAll(o => IsFinger(o.bone, to));
            foreach (var o in a.boneOffsets.Where(o => IsFinger(o.bone, from)))
            {
                var name = to + ((HumanBodyBones)o.bone).ToString().Substring(from.Length);
                copies.Add(new BoneOffset { bone = (int)Enum.Parse(typeof(HumanBodyBones), name), euler = new Vector3(o.euler.x, -o.euler.y, -o.euler.z) });
            }
            a.boneOffsets.AddRange(copies);
        }

        static bool IsFinger(int bone, string side)
        {
            var name = ((HumanBodyBones)bone).ToString();
            return name.StartsWith(side) && (name.EndsWith("Proximal") || name.EndsWith("Intermediate") || name.EndsWith("Distal"));
        }

        // ---------------- 表情 ----------------

        void ExpressionPanel(VisualElement p)
        {
            var a = Actor;
            var label = a.expressionId.StartsWith("clip:") ? System.IO.Path.GetFileNameWithoutExtension(a.expressionId.Substring(5))
                : a.expressionId == "custom" ? "カスタム" : ExpressionLibrary.Get(a.expressionId).name;
            Controls.Header(p, "現在: " + label);
            Controls.Slider(p, "強さ", 0, 1.3f, a.expressionWeight, 1, v => Edit("expr-weight", () => Actor.expressionWeight = v));
            Controls.Button(p, "手動の調整を消す", () => Apply("shape-reset", () => Actor.shapes.Clear()));
            var rig = Rig;
            if (rig?.Face == null) { Controls.Note(p, "アバターを読み込むと BlendShape を調整できます。"); return; }

            Controls.Button(p, "AnimationClipとして保存...", () =>
            {
                var path = EditorUtility.SaveFilePanelInProject("表情を保存", "expression", "anim", "新しいAnimationClipを作ります(元のFXは変更しません)");
                if (string.IsNullOrEmpty(path)) return;
                if (AssetDatabase.LoadMainAssetAtPath(path) != null) { SetStatus("同じ名前のアセットがあります。別の名前にしてください。"); return; }
                session.MarkDirty();
                session.Apply(export.width / (float)export.height);
                FaceController.SaveClip(Rig, path);
                SetStatus("保存しました: " + path);
            });

            Controls.Header(p, "BlendShape (顔)");
            var search = new TextField("絞り込み") { value = shapeSearch, tooltip = "例: eye, mouth, brow, まばたき" };
            var list = new VisualElement();
            var groups = Controls.Row(p);
            foreach (var (text, word) in new[] { ("目", "eye"), ("口", "mouth"), ("眉", "brow"), ("全部", "") })
                Controls.Button(groups, text, () => search.value = word);
            search.RegisterValueChangedCallback(e => { shapeSearch = e.newValue; ShapeList(list, rig.Face); });
            p.Add(search);
            p.Add(list);
            ShapeList(list, rig.Face);
        }

        void ShapeList(VisualElement list, SkinnedMeshRenderer renderer)
        {
            list.Clear();
            var mesh = renderer.sharedMesh;
            var rendererName = renderer.name;
            var shown = 0;
            var total = 0;
            for (int i = 0; i < mesh.blendShapeCount; i++)
            {
                var name = mesh.GetBlendShapeName(i);
                if (name.StartsWith("vrc.")) continue;
                if (shapeSearch.Length > 0 && name.IndexOf(shapeSearch, StringComparison.OrdinalIgnoreCase) < 0 &&
                    !(shapeSearch == "brow" && name.Contains("眉"))) continue;
                total++;
                if (shown >= 60) continue;
                shown++;
                var existing = Actor.shapes.FirstOrDefault(o => o.renderer == rendererName && o.shape == name);
                var current = existing?.value ?? renderer.GetBlendShapeWeight(i);
                var shape = name;
                var slider = new Slider(name, 0, 100) { value = current, showInputField = true, tooltip = name };
                slider.RegisterValueChangedCallback(e => Edit("shape-" + shape, () =>
                {
                    var o = Actor.shapes.FirstOrDefault(x => x.renderer == rendererName && x.shape == shape);
                    if (o == null) Actor.shapes.Add(o = new ShapeOverride { renderer = rendererName, shape = shape });
                    o.value = e.newValue;
                }));
                list.Add(slider);
            }
            if (total > shown) Controls.Note(list, $"ほか {total - shown} 件。絞り込みで表示できます。");
        }

        // ---------------- カメラ ----------------

        void CameraPanel(VisualElement p)
        {
            var c = State.camera;
            Controls.Header(p, "レンズ");
            var row = Controls.Row(p);
            foreach (var mm in new[] { 18, 24, 35, 50, 70, 85, 105, 135 })
                Controls.Button(row, mm + "mm", () => Apply("focal", () => State.camera.focalLength = mm));
            Controls.Slider(p, "焦点距離 (mm)", 18, 200, c.focalLength, Framing.Get(c.framing).focal, v => Edit("focal", () => State.camera.focalLength = v),
                "長いほど圧縮され、顔が歪みにくくなります");
            Controls.Note(p, "センサーは35mmフルサイズ相当(縦横は画像の向きに合わせます)。");
            Controls.Toggle(p, "平行投影", c.orthographic, v => Edit("ortho", () => State.camera.orthographic = v));
            Controls.Header(p, "位置と向き");
            Controls.Slider(p, "回り込み", -180, 180, c.yaw, Framing.Get(c.framing).yaw, v => Edit("cam-yaw", () => State.camera.yaw = v));
            Controls.Slider(p, "見下ろし", -60, 75, c.pitch, Framing.Get(c.framing).pitch, v => Edit("cam-pitch", () => State.camera.pitch = v));
            Controls.Slider(p, "傾き", -90, 90, c.roll, Framing.Get(c.framing).roll, v => Edit("cam-roll", () => State.camera.roll = v));
            Controls.Slider(p, "ズーム", 0.2f, 6, c.zoom, 1, v => Edit("cam-zoom", () => State.camera.zoom = v));
            Controls.Slider(p, "横移動", -1, 1, c.pan.x, 0, v => Edit("cam-panx", () => State.camera.pan.x = v));
            Controls.Slider(p, "縦移動", -1, 1, c.pan.y, Framing.Get(c.framing).panY, v => Edit("cam-pany", () => State.camera.pan.y = v));
            Controls.Button(p, "自動構図に戻す", () => Apply("camera-reset", () => Framing.ApplyPreset(State.camera, State.camera.framing)));

            Controls.Header(p, "Scene Viewと同期");
            var sync = Controls.Row(p);
            Controls.Button(sync, "Scene Viewの角度を取り込む", () =>
            {
                var view = SceneView.lastActiveSceneView;
                if (view == null) { SetStatus("Scene Viewが開いていません。"); return; }
                var e = view.camera.transform.eulerAngles;
                Apply("from-scene", () =>
                {
                    State.camera.yaw = Mathf.DeltaAngle(180, e.y);
                    State.camera.pitch = Mathf.Clamp(Mathf.DeltaAngle(0, e.x), -60, 75);
                });
            });
            Controls.Button(sync, "Scene Viewへ反映", () =>
            {
                var view = SceneView.lastActiveSceneView;
                if (view == null || session.Camera == null) { SetStatus("Scene Viewが開いていません。"); return; }
                var t = session.Camera.transform;
                var distance = Vector3.Distance(t.position, session.CameraTarget);
                view.LookAt(session.CameraTarget, t.rotation, distance * 0.5f);
            }, "撮影用の空間はScene Viewに表示されません。角度と注視点だけを合わせます。");
        }

        // ---------------- 照明 ----------------

        void LightingPanel(VisualElement p)
        {
            var l = State.lighting;
            Controls.Header(p, "照明: " + LightingLibrary.Get(l.id).name);
            Controls.Note(p, "lilToonは明るさに上限があるため、全体の明るさは「効果」の露出で調整してください。");
            Controls.Color(p, "環境光", l.ambient, v => Edit("ambient", () => State.lighting.ambient = v));
            Light(p, "キー(主光)", "key", () => State.lighting.key, true);
            Light(p, "フィル(補助・顔明かり)", "fill", () => State.lighting.fill, false);
            Light(p, "リム(輪郭)", "rim", () => State.lighting.rim, true);
            Light(p, "バック(逆光)", "back", () => State.lighting.back, true);
            Light(p, "トップ(天井)", "top", () => State.lighting.top, true);
        }

        void Light(VisualElement p, string label, string key, Func<LightState> get, bool shadows)
        {
            var light = get();
            var fold = new Foldout { text = label, value = light.enabled && light.intensity > 0, viewDataKey = "yps-light-" + key };
            p.Add(fold);
            var basis = LightingLibrary.Get(State.lighting.id).make();
            var reset = key == "key" ? basis.key : key == "fill" ? basis.fill : key == "rim" ? basis.rim : key == "back" ? basis.back : basis.top;
            Controls.Toggle(fold, "点灯", light.enabled, v => Edit(key + "-on", () =>
            {
                get().enabled = v;
                if (v && get().intensity <= 0) get().intensity = 0.5f;
            }));
            Controls.Slider(fold, "強さ", 0, 2, light.intensity, reset.intensity, v => Edit(key + "-i", () => { get().intensity = v; if (v > 0) get().enabled = true; }));
            Controls.Slider(fold, "方向 (左右)", -180, 180, light.yaw, reset.yaw, v => Edit(key + "-yaw", () => { get().yaw = v; get().world = false; }), "0はカメラ側の正面");
            Controls.Slider(fold, "高さ", -30, 90, light.pitch, reset.pitch, v => Edit(key + "-pitch", () => get().pitch = v));
            Controls.Slider(fold, "色温度 (K)", 2000, 15000, light.temperature, reset.temperature, v => Edit(key + "-k", () => get().temperature = v));
            Controls.Color(fold, "色", light.color, v => Edit(key + "-c", () => get().color = v));
            if (!shadows) return;
            Controls.Toggle(fold, "影", light.shadows, v => Edit(key + "-s", () => get().shadows = v));
            Controls.Slider(fold, "影の濃さ", 0, 1, light.shadowStrength, reset.shadowStrength, v => Edit(key + "-ss", () => get().shadowStrength = v));
        }

        // ---------------- 背景 ----------------

        void BackgroundPanel(VisualElement p)
        {
            var b = State.background;
            var def = BackgroundLibrary.Get(b.id);
            Controls.Header(p, "背景: " + def.name);
            Controls.Toggle(p, "床を表示", b.floor, v => Edit("floor", () => State.background.floor = v));
            Controls.Toggle(p, "接地の影", b.shadow, v => Edit("shadow", () => State.background.shadow = v));
            Controls.Slider(p, "明るさ", 0.2f, 2, b.brightness, 1, v => Edit("bg-bright", () => State.background.brightness = v), "空や背景幕の明るさ");
            Controls.Slider(p, "模様の回転", -180, 180, b.yaw, 0, v => Edit("bg-yaw", () => State.background.yaw = v));
            Controls.Toggle(p, "単色/グラデにする", b.overrideColors, v => Apply("bg-override", () => State.background.overrideColors = v),
                "背景のセットを外して、指定した2色のグラデーションにします");
            if (b.overrideColors)
            {
                Controls.Color(p, "色1 (下)", b.color1, v => Edit("bg-c1", () => State.background.color1 = v));
                Controls.Color(p, "色2 (上)", b.color2, v => Edit("bg-c2", () => State.background.color2 = v));
            }
            Controls.Header(p, "画像背景");
            Controls.Note(p, "画像ファイルをプレビューへドラッグ&ドロップしても設定できます。");
            Controls.Button(p, "画像を選ぶ...", () =>
            {
                var path = EditorUtility.OpenFilePanelWithFilters("背景画像", "", new[] { "画像", "png,jpg,jpeg" });
                if (!string.IsNullOrEmpty(path)) UseImage(path);
            });
            if (def.id != "image") return;
            Controls.Note(p, b.imagePath);
            Controls.Slider(p, "拡大", 0.5f, 3, b.imageZoom, 1, v => Edit("img-zoom", () => State.background.imageZoom = v));
            Controls.Slider(p, "横位置", -1, 1, b.imageOffset.x, 0, v => Edit("img-x", () => State.background.imageOffset.x = v));
            Controls.Slider(p, "縦位置", -1, 1, b.imageOffset.y, 0, v => Edit("img-y", () => State.background.imageOffset.y = v));
        }

        // ---------------- 小物 ----------------

        void PropsPanel(VisualElement p)
        {
            var a = Actor;
            Controls.Header(p, "配置中の小物");
            if (a.props.Count == 0) Controls.Note(p, "下の一覧の「＋」で追加します。");
            var attachIds = new[] { PropAttach.World, PropAttach.BothHands, (int)HumanBodyBones.LeftHand, (int)HumanBodyBones.RightHand, (int)HumanBodyBones.Head, (int)HumanBodyBones.Chest, (int)HumanBodyBones.Hips }
                .Select(i => i.ToString()).ToArray();
            var attachNames = new[] { "ワールド(置く)", "両手", "左手", "右手", "頭", "胸", "腰" };
            for (int i = 0; i < a.props.Count; i++)
            {
                var index = i;
                var prop = a.props[i];
                var def = PropLibrary.Get(prop.id);
                var fold = new Foldout { text = def?.name ?? prop.id, value = true };
                p.Add(fold);
                Controls.Dropdown(fold, "付ける場所", attachIds, attachNames, prop.attach.ToString(), v => Edit("prop-attach", () => Actor.props[index].attach = int.Parse(v)));
                var axes = new[] { "左右", "上下", "前後" };
                for (int k = 0; k < 3; k++)
                {
                    var axis = k;
                    Controls.Slider(fold, axes[axis], -1, 1.8f, prop.position[axis], 0, v => Edit($"prop{index}p{axis}", () => Actor.props[index].position[axis] = v));
                }
                for (int k = 0; k < 3; k++)
                {
                    var axis = k;
                    Controls.Slider(fold, "回転 " + "XYZ"[axis], -180, 180, prop.euler[axis], 0, v => Edit($"prop{index}r{axis}", () => Actor.props[index].euler[axis] = v));
                }
                Controls.Slider(fold, "大きさ", 0.2f, 3, prop.scale, 1, v => Edit($"prop{index}s", () => Actor.props[index].scale = v));
                if (def != null && !def.furniture)
                    Controls.Button(fold, "手の形を合わせる", () => Apply("prop-hand", () =>
                    {
                        var target = Actor.props[index].attach;
                        if (target == (int)HumanBodyBones.LeftHand || target == PropAttach.BothHands) Actor.handLeft = def.hand;
                        if (target == (int)HumanBodyBones.RightHand || target == PropAttach.BothHands) Actor.handRight = def.hand;
                    }));
                Controls.Button(fold, "削除", () => Apply("prop-remove", () => Actor.props.RemoveAt(index)));
            }
        }

        // ---------------- 効果 ----------------

        void EffectsPanel(VisualElement p)
        {
            var s = State.post;
            var d = FilterLibrary.Get(s.id).make();
            void S(string label, float min, float max, float value, float reset, string key, Action<PostState, float> set) =>
                Controls.Slider(p, label, min, max, value, reset, v => Edit("fx-" + key, () => set(State.post, v)));

            Controls.Header(p, "色と明るさ");
            Controls.Toggle(p, "白飛び防止", s.autoExposure, v => Edit("auto-exposure", () => State.post.autoExposure = v), "アバターが明るすぎる場合に露出を自動で下げます");
            S("露出", -2, 2, s.exposure, d.exposure, "exposure", (x, v) => x.exposure = v);
            S("コントラスト", 0.5f, 1.6f, s.contrast, d.contrast, "contrast", (x, v) => x.contrast = v);
            S("彩度", 0, 2, s.saturation, d.saturation, "saturation", (x, v) => x.saturation = v);
            S("色温度", -1, 1, s.temperature, d.temperature, "temperature", (x, v) => x.temperature = v);
            S("色かぶり", -1, 1, s.tint, d.tint, "tint", (x, v) => x.tint = v);
            Controls.Color(p, "影の色", s.lift, v => Edit("fx-lift", () => State.post.lift = v));
            Controls.Color(p, "全体の色", s.gain, v => Edit("fx-gain", () => State.post.gain = v));
            S("トーンマップ", 0, 1, s.tonemap, d.tonemap, "tonemap", (x, v) => x.tonemap = v);
            S("黒を浮かせる", 0, 1, s.fade, d.fade, "fade", (x, v) => x.fade = v);

            Controls.Header(p, "レンズ効果");
            S("背景ボケ", 0, 1, s.dof, d.dof, "dof", (x, v) => x.dof = v);
            S("ピント位置 (m)", -0.5f, 0.5f, s.focusOffset, 0, "focus", (x, v) => x.focusOffset = v);
            S("ブルーム", 0, 1.5f, s.bloom, d.bloom, "bloom", (x, v) => x.bloom = v);
            S("ブルーム閾値", 0.5f, 1.2f, s.bloomThreshold, d.bloomThreshold, "threshold", (x, v) => x.bloomThreshold = v);
            S("ふんわり", 0, 1, s.softness, d.softness, "softness", (x, v) => x.softness = v);
            S("周辺減光", 0, 1, s.vignette, d.vignette, "vignette", (x, v) => x.vignette = v);
            S("粒子", 0, 1, s.grain, d.grain, "grain", (x, v) => x.grain = v);
            S("色収差", 0, 1, s.chromatic, d.chromatic, "chromatic", (x, v) => x.chromatic = v);
            S("シャープ", 0, 1, s.sharpen, d.sharpen, "sharpen", (x, v) => x.sharpen = v);
            S("歪み", -0.5f, 0.5f, s.distortion, 0, "distortion", (x, v) => x.distortion = v);
            S("霧", 0, 1, s.fog, d.fog, "fog", (x, v) => x.fog = v);
            Controls.Color(p, "霧の色", s.fogColor, v => Edit("fx-fogcolor", () => State.post.fogColor = v));
            Controls.Note(p, "透過・アバターのみの書き出しでは、画面全体にかかる効果(ボケ・ブルーム等)は適用されません。");
        }

        // ---------------- 衣装 ----------------

        void OutfitPanel(VisualElement p)
        {
            var rig = Rig;
            if (rig == null) { Controls.Note(p, "アバターを読み込んでください。"); return; }
            Controls.Header(p, "表示する部分");
            Controls.Note(p, "撮影用の複製だけを切り替えます。元のアバターは変わりません。");
            foreach (var r in rig.Root.GetComponentsInChildren<Renderer>(true).Select(r => r).GroupBy(r => r.name).Select(g => g.First()))
            {
                var name = r.name;
                var byDefault = !rig.HiddenByDefault.Contains(r);
                var on = !Actor.hiddenRenderers.Contains(name) && (byDefault || Actor.shownRenderers.Contains(name));
                Controls.Toggle(p, name, on, v => Edit("renderer-" + name, () =>
                {
                    Actor.hiddenRenderers.Remove(name);
                    Actor.shownRenderers.Remove(name);
                    if (!v) Actor.hiddenRenderers.Add(name);
                    else if (!byDefault) Actor.shownRenderers.Add(name);
                }));
            }
            Controls.Header(p, "衣装・髪などのBlendShape");
            var others = rig.Renderers.Where(r => r != rig.Face && r.sharedMesh.blendShapeCount > 0).ToList();
            foreach (var r in others)
            {
                var fold = new Foldout { text = r.name, value = false };
                p.Add(fold);
                var list = fold.contentContainer;
                var renderer = r;
                fold.RegisterValueChangedCallback(e =>
                {
                    if (e.target != fold || !e.newValue || list.childCount > 0) return;
                    var previous = shapeSearch;
                    shapeSearch = "";
                    ShapeList(list, renderer);
                    shapeSearch = previous;
                });
            }
            Controls.Note(p, "髪や尻尾の揺れは「揺れ物」タブの撮影用シミュレーションで調整します。オフのときは初期の形のまま写ります。");
            if (session.Warnings.Count > 0) Controls.Note(p, string.Join("\n", session.Warnings));
        }

        // ---------------- ギャラリー ----------------

        void GalleryPanel(VisualElement p)
        {
            Controls.Header(p, "撮った写真");
            Controls.Note(p, "保存先: " + PhotoExport.Folder(export));
            Controls.Button(p, "一覧を更新", RebuildStrip);
            if (!selectedKey.StartsWith("photo:")) return;
            var file = selectedKey.Substring(6);
            if (!System.IO.File.Exists(file)) return;
            Controls.Note(p, System.IO.Path.GetFileName(file));
            var image = new Image { image = LoadPhoto(file), scaleMode = ScaleMode.ScaleToFit };
            image.style.height = 260;
            p.Add(image);
            Controls.Button(p, "画像を開く", () => EditorUtility.OpenWithDefaultApp(file));
            Controls.Button(p, "フォルダで表示", () => EditorUtility.RevealInFinder(file));
            Controls.Button(p, "クリップボードにコピー", () => SetStatus(PhotoExport.CopyToClipboard(file) ? "コピーしました。" : "コピーできませんでした。"));
        }
    }
}

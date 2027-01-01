using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Ymi.PhotoStudio.Mmd;

namespace Ymi.PhotoStudio
{
    /// <summary>MMDタブ。読み込み・対応表・再生位置・動画への組み立て。</summary>
    public sealed partial class StudioWindow
    {
        [SerializeField] MmdCameraSettings mmdCamera = new MmdCameraSettings();
        [SerializeField] string mmdLight = "";
        [SerializeField] string mmdAudio = "";
        [SerializeField] float mmdTime;

        public MmdCameraSettings MmdCameraSettings => mmdCamera;
        public string MmdAudio => mmdAudio;

        static readonly string[] MmdExtensions = { ".vmd", ".vpd", ".pmx", ".pmd", ".wav", ".mp3", ".ogg" };

        void RegisterMmdDrop(VisualElement root)
        {
            root.RegisterCallback<DragUpdatedEvent>(e =>
            {
                if (DragAndDrop.paths.Any(IsMmdFile)) DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            });
            root.RegisterCallback<DragPerformEvent>(e =>
            {
                var paths = DragAndDrop.paths.Where(IsMmdFile).Select(Path.GetFullPath).ToArray();
                if (paths.Length == 0) return;
                DragAndDrop.AcceptDrag();
                SelectTab("mmd");
                SetStatus(string.Join(" / ", paths.Select(p => MmdImport(p).message)));
            });
        }

        static bool IsMmdFile(string path) => MmdExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

        /// <summary>ファイル名ではなく中身で種類を判定して割り当てる。slot を指定すると表情・リップとして扱う。</summary>
        public (bool ok, string kind, string message) MmdImport(string path, string slot = null)
        {
            var name = Path.GetFileName(path);
            try
            {
                if (!File.Exists(path)) return (false, "", "ファイルがありません: " + name);
                path = Path.GetFullPath(path).Replace('\\', '/');
                var extension = Path.GetExtension(path).ToLowerInvariant();
                if (extension == ".wav" || extension == ".mp3" || extension == ".ogg")
                {
                    mmdAudio = path;
                    return Done("audio", $"{name}: 音声を指定しました");
                }
                if (extension == ".pmx" || extension == ".pmd")
                {
                    var skeleton = MmdModel.Read(path).Skeleton();
                    EditActorMmd("mmd-model", a => a.mmd.sourceModel = path);
                    return Done("model", $"{name}: モーションの元モデルにしました(腕の角度 {skeleton.armAngle:0.#}度)");
                }
                var motion = MmdLibrary.Load(path);
                var kind = slot ?? (extension == ".vpd" ? "pose" : motion.Kind);
                switch (kind)
                {
                    case "camera":
                        if (motion.cameras.Count == 0) return (false, kind, name + ": カメラのデータがありません");
                        mmdCamera.path = path;
                        mmdCamera.enabled = true;
                        mmdCamera.scale = AvatarMmdScale();
                        ApplyMmdCamera();
                        return Done(kind, $"{name}: カメラモーション({motion.Seconds:0.0}秒)");
                    case "motion":
                    case "pose":
                        if (!motion.HasBones) return (false, kind, name + ": ボーンのデータがありません");
                        EditActorMmd("mmd-motion", a => { a.poseId = MmdPlayer.PoseId; a.clipPath = path; a.clipTime = 0; });
                        mmdTime = 0;
                        return Done(kind, $"{name}: {(kind == "pose" ? "ポーズ" : $"モーション({motion.Seconds:0.0}秒)")}");
                    case "face":
                    case "lip":
                        if (!motion.HasMorphs) return (false, kind, name + ": 表情のデータがありません");
                        EditActorMmd("mmd-" + kind, a => { if (kind == "face") a.mmd.facePath = path; else a.mmd.lipPath = path; });
                        return Done(kind, $"{name}: {(kind == "lip" ? "リップ" : "表情")}モーション");
                    case "light":
                        mmdLight = path;
                        ApplyMmdLight(motion, mmdTime);
                        return Done(kind, $"{name}: ライト・影(時刻に合わせて照明に反映します)");
                    default:
                        return (false, kind, name + ": 使えるデータがありません");
                }
            }
            catch (Exception e)
            {
                return (false, "", $"{name}: {e.Message}");
            }

            (bool, string, string) Done(string kind, string message)
            {
                if (tab == "mmd") RebuildDetail();
                RequestRender();
                return (true, kind, message);
            }
        }

        void EditActorMmd(string key, Action<ActorState> change) => Edit(key, () => change(Actor));

        /// <summary>1 MMD単位の長さ。今のアバターの脚の長さから決める。</summary>
        float AvatarMmdScale(AvatarRig rig = null)
        {
            EnsureRig();
            rig = rig ?? Rig;
            return rig == null ? 0 : rig.LegLength * rig.Root.transform.localScale.x / MmdSkeleton.Standard.LegLength;
        }

        void ApplyMmdCamera(string key = "mmd-camera")
        {
            if (!mmdCamera.enabled || string.IsNullOrEmpty(mmdCamera.path)) return;
            var aspect = PhotoAspect;
            var view = MmdCamera.Evaluate(MmdLibrary.TryLoad(mmdCamera.path), mmdCamera, mmdTime, 0, aspect);
            if (view == null) return;
            Edit(key, () =>
            {
                var c = State.camera;
                c.free = true;
                c.position = view.Value.position;
                c.euler = view.Value.euler;
                c.focalLength = MmdCamera.FocalLength(view.Value.fov, aspect);
                c.orthographic = view.Value.orthographic;
            });
        }

        /// <summary>MMDのライト(色と向き)をキーライトへ移す。</summary>
        void ApplyMmdLight(VmdMotion motion, float seconds, string key = "mmd-light")
        {
            if (motion == null || motion.lights.Count == 0 && motion.shadows.Count == 0) return;
            Edit(key, () => MmdLight.Apply(motion, seconds * VmdMotion.Fps, State.lighting.key));
        }

        public void MmdSeek(float seconds)
        {
            mmdTime = Mathf.Max(0, seconds);
            Edit("mmd-time", () => { foreach (var a in State.actors) if (a.poseId == MmdPlayer.PoseId) a.clipTime = mmdTime; });
            // 同じキーにまとめて、スライダーの1回の操作が Undo の1件になるようにする
            ApplyMmdCamera("mmd-time");
            ApplyMmdLight(MmdLibrary.TryLoad(mmdLight), mmdTime, "mmd-time");
        }

        /// <summary>今の設定から動画プロジェクトを組み立てて、動画モードへ切り替える。</summary>
        public string MmdBuildVideo()
        {
            var actors = State.actors.Take(Mathf.Max(1, VideoSources.Count)).ToList();
            if (VideoSources.Count == 0) return "先にアバターを選んでください。";
            var seconds = actors.Where(a => a.poseId == MmdPlayer.PoseId).Select(a => MmdPlayer.Seconds(a.clipPath, a.mmd)).DefaultIfEmpty(0).Max();
            var camera = MmdLibrary.TryLoad(mmdCamera.path);
            if (camera != null) seconds = Mathf.Max(seconds, camera.Seconds);
            if (seconds <= 0) return "モーションかカメラのVMDを読み込んでください。";

            SetVideoMode(true);
            if (video == null) video = new VideoView(this);
            // 動画は写真のカメラの位置を引き継ぐ。カメラVMDが無いと上半身などの構図で踊りがはみ出すので、
            // 自由カメラでなければ一時的に全身構図にしてから写し取る
            var framing = (camera == null || !mmdCamera.enabled) && !State.camera.free ? JsonUtility.ToJson(State.camera) : null;
            try
            {
                if (framing != null) { Framing.ApplyPreset(State.camera, "full"); session.MarkDirty(); }
                video.NewFromPhoto();
            }
            finally
            {
                if (framing != null) { State.camera = JsonUtility.FromJson<CameraState>(framing); session.MarkDirty(); }
            }
            var p = video.Project.Clone();
            p.title = "MMD";
            p.frames = Mathf.Max(2, Mathf.CeilToInt((float)(seconds * p.Fps)));
            for (int i = 0; i < p.clips.Count; i++)
            {
                var a = actors[Mathf.Min(p.clips[i].actor, actors.Count - 1)];
                p.clips[i].length = p.frames;
                if (a.poseId != MmdPlayer.PoseId) continue;
                p.clips[i] = new Clip
                {
                    actor = p.clips[i].actor, kind = MmdPlayer.PoseId, id = a.clipPath, start = 0, length = p.frames, blend = 0,
                    mirror = a.mirror, mmd = JsonUtility.FromJson<MmdSettings>(JsonUtility.ToJson(a.mmd)),
                };
                p.baseState.actors[p.clips[i].actor].clipTime = 0;
            }
            p.mmdCamera = JsonUtility.FromJson<MmdCameraSettings>(JsonUtility.ToJson(mmdCamera));
            if (camera == null || !mmdCamera.enabled) FollowMotion(p, actors[0], (float)seconds);
            p.mmdLight = mmdLight;
            if (File.Exists(mmdAudio)) p.audio.Add(new AudioItem { path = mmdAudio });
            video.Replace(p);
            return $"MMD動画を作りました({seconds:0.0}秒)。";
        }

        /// <summary>カメラVMDが無いと踊りの移動で画面から出るので、腰を追うカメラ位置のキーを打つ(後から編集できる)。</summary>
        void FollowMotion(VideoProject p, ActorState actor, float seconds)
        {
            if (actor.poseId != MmdPlayer.PoseId) return;
            var motion = MmdLibrary.TryLoad(actor.clipPath);
            if (motion == null || !motion.HasBones) return;
            var skeleton = MmdLibrary.Skeleton(actor.mmd);
            var scale = AvatarMmdScale(session.Rigs.Count > 0 ? session.Rigs[0] : null) * (MmdSkeleton.Standard.LegLength / Mathf.Max(0.1f, skeleton.LegLength)) * Mathf.Max(0.01f, actor.mmd.motionScale);
            const float interval = 0.5f;
            var path = MmdFollow.Path(motion, skeleton, actor.mmd, actor.mirror, actor.yaw, scale, seconds, interval);
            // 今の写真の構図は現在の時刻の姿勢に合わせたものなので、そこからの差だけ動かす
            var origin = path[Mathf.Clamp(Mathf.RoundToInt(actor.clipTime / interval), 0, path.Length - 1)];
            if (path.All(v => (v - origin).sqrMagnitude < 0.01f)) return;
            var track = new Track { target = "camera0", channel = "position" };
            for (int i = 0; i < path.Length; i++)
            {
                var frame = Mathf.Min(p.frames - 1, p.Frame(i * interval));
                if (track.keys.Count > 0 && frame <= track.keys[track.keys.Count - 1].frame) continue;
                var at = p.baseState.camera.position + path[i] - origin;
                track.keys.Add(new Key { frame = frame, v = new[] { at.x, at.y, at.z } });
            }
            p.tracks.RemoveAll(t => t.target == track.target && t.channel == track.channel);
            p.tracks.Add(track);
        }

        void MmdFileRow(VisualElement p, string label, string value, string extension, Action<string> set, Action clear)
        {
            var row = Controls.Row(p);
            var name = new Label($"{label}: {(string.IsNullOrEmpty(value) ? "なし" : Path.GetFileName(value))}") { tooltip = value };
            name.AddToClassList("grow");
            row.Add(name);
            Controls.Button(row, "選ぶ", () =>
            {
                var path = EditorUtility.OpenFilePanel(label, "", extension);
                if (!string.IsNullOrEmpty(path)) set(path);
            });
            if (clear != null && !string.IsNullOrEmpty(value)) Controls.Button(row, "外す", () => { clear(); RebuildDetail(); RequestRender(); });
        }

        void MmdPanel(VisualElement p)
        {
            var a = Actor;
            void Import(string path, string slot = null) => SetStatus(MmdImport(path, slot).message);
            var body = a.poseId == MmdPlayer.PoseId ? a.clipPath : "";

            Controls.Header(p, "読み込み(ウィンドウへのドロップも可)");
            MmdFileRow(p, "モーション(VMD/VPD)", body, "vmd,vpd", x => Import(x),
                () => Edit("mmd-clear", () => { a.poseId = "natural_stand"; a.clipPath = ""; }));
            MmdFileRow(p, "表情VMD", a.mmd.facePath, "vmd", x => Import(x, "face"), () => Edit("mmd-face", () => a.mmd.facePath = ""));
            MmdFileRow(p, "リップVMD", a.mmd.lipPath, "vmd", x => Import(x, "lip"), () => Edit("mmd-lip", () => a.mmd.lipPath = ""));
            MmdFileRow(p, "カメラVMD", mmdCamera.path, "vmd", x => Import(x, "camera"), () => mmdCamera.path = "");
            MmdFileRow(p, "ライトVMD", mmdLight, "vmd", x => Import(x, "light"), () => mmdLight = "");
            MmdFileRow(p, "元モデル(PMX/PMD・任意)", a.mmd.sourceModel, "pmx,pmd", x => Import(x), () => Edit("mmd-model", () => a.mmd.sourceModel = ""));
            var modelError = MmdLibrary.ModelError(a.mmd);
            if (modelError != null)
            {
                p.Add(new HelpBox("元モデルを読めないため、標準比率の骨格で再生しています。\n" +
                    $"ファイル: {a.mmd.sourceModel}\n原因: {modelError}\n" +
                    "影響: 腕の角度・ボーン構成・付与・IKがモデルと違うため、姿勢が原作とずれます。\n" +
                    "対処: ファイルを直して「読み直す」か、別のPMX/PMDを選んでください。", HelpBoxMessageType.Error));
                Controls.Button(p, "読み直す", () => { MmdLibrary.Retry(a.mmd); SetStatus(MmdLibrary.ModelError(a.mmd) ?? "元モデルを読み込みました"); Edit("mmd-model", () => { }); });
            }
            MmdFileRow(p, "音声", mmdAudio, "wav,mp3,ogg", x => Import(x), () => mmdAudio = "");
            Controls.Note(p, "利用規約で使用が認められたモデル・モーション・音声だけを使ってください。ステージは「背景」タブで選びます。");

            var length = string.IsNullOrEmpty(body) ? 0 : MmdPlayer.Seconds(body, a.mmd);
            var cameraLength = MmdLibrary.TryLoad(mmdCamera.path)?.Seconds ?? 0;
            var max = Mathf.Max(length, cameraLength);
            if (max > 0)
            {
                Controls.Header(p, "プレビュー");
                Controls.Slider(p, "時刻(秒)", 0, max, Mathf.Min(mmdTime, max), 0, MmdSeek);
                Controls.Button(p, "この内容で動画を作る", () => SetStatus(MmdBuildVideo()));
                Controls.Button(p, "マネキンや自作サンプルで試す", MmdSample.Export);
            }

            Controls.Header(p, "動きの調整");
            void Set(Action change) => Edit("mmd-settings", change);
            var s = a.mmd;
            Controls.Dropdown(p, "足のIK", new[] { "0", "1", "2" }, new[] { "自動", "常にIK", "常にFK" }, s.ikMode.ToString(), v => Set(() => s.ikMode = int.Parse(v)));
            Controls.Toggle(p, "移動(Root Motion)", s.rootMotion, v => Set(() => s.rootMotion = v));
            Controls.Toggle(p, "左右反転", a.mirror, v => Set(() => a.mirror = v));
            Controls.Toggle(p, "接地中の足を固定", s.footLock, v => Set(() => s.footLock = v));
            Controls.Toggle(p, "足を床より下げない", s.ground, v => Set(() => s.ground = v));
            Controls.Toggle(p, "手が胴・頭に入らないようにする", s.armAvoid, v => Set(() => s.armAvoid = v));
            Controls.Toggle(p, "肩・首の回り過ぎを抑える", s.limitJoints, v => Set(() => s.limitJoints = v));
            Controls.Toggle(p, "指のキーがない手は力を抜く", s.relaxedHands, v => Set(() => s.relaxedHands = v));
            Controls.Slider(p, "腕を開く(度)", -15, 30, s.armSpread, 0, v => Set(() => s.armSpread = v));
            Controls.Slider(p, "移動量の倍率", 0.3f, 2f, s.motionScale, 1, v => Set(() => s.motionScale = v));
            Controls.Slider(p, "高さ補正(m)", -0.3f, 0.3f, s.height, 0, v => Set(() => s.height = v));
            Controls.Slider(p, "元モデルの腕の下がり(度)", 0, 50, s.armAngle, 37, v => Set(() => s.armAngle = v));
            Controls.Slider(p, "表情の強さ", 0, 1.5f, s.morphStrength, 1, v => Set(() => s.morphStrength = v));

            if (!string.IsNullOrEmpty(mmdCamera.path))
            {
                Controls.Header(p, "カメラの補正(VMDは変えません)");
                void Cam(string label, float min, float max2, float value, float reset, Action<float> set) =>
                    Controls.Slider(p, label, min, max2, value, reset, v => { set(v); ApplyMmdCamera(); });
                Controls.Toggle(p, "VMDカメラを使う", mmdCamera.enabled, v => { mmdCamera.enabled = v; ApplyMmdCamera(); });
                Controls.Toggle(p, "原作どおり(下の補正を使わない)", mmdCamera.mode == MmdCameraMode.Original,
                    v => { mmdCamera.mode = v ? MmdCameraMode.Original : MmdCameraMode.Adjusted; ApplyMmdCamera(); });
                Cam("高さ(m)", -1, 1, mmdCamera.height, 0, v => mmdCamera.height = v);
                Cam("距離の倍率", 0.3f, 3, mmdCamera.distance, 1, v => mmdCamera.distance = v);
                Cam("画角の倍率", 0.5f, 2, mmdCamera.fov, 1, v => mmdCamera.fov = v);
                Cam("注視点の上下(m)", -0.5f, 0.5f, mmdCamera.targetOffset.y, 0, v => mmdCamera.targetOffset.y = v);
                Cam("左右のずらし(m)", -1, 1, mmdCamera.offset.x, 0, v => mmdCamera.offset.x = v);
                Cam("平滑化(秒)", 0, 1, mmdCamera.smoothing, 0, v => mmdCamera.smoothing = v);
                Cam("開始のずれ(秒)", -10, 10, mmdCamera.offsetSeconds, 0, v => mmdCamera.offsetSeconds = v);
                Controls.Toggle(p, "床より下に行かない", mmdCamera.keepAboveFloor, v => { mmdCamera.keepAboveFloor = v; ApplyMmdCamera(); });
                Controls.Toggle(p, "縦動画では距離を離す", mmdCamera.fitVertical, v => { mmdCamera.fitVertical = v; ApplyMmdCamera(); });
            }

            MmdMappingPanel(p, a);
        }

        void MmdMappingPanel(VisualElement p, ActorState a)
        {
            EnsureRig();
            var rig = Rig;
            if (rig == null || rig.Source == null) return;
            var avatar = rig.Source.name;
            var map = MmdMapping.Load(avatar);
            void Save() { map.Save(avatar); RequestRender(); }

            if (a.poseId == MmdPlayer.PoseId)
            {
                var morphs = MmdPlayer.Motions(a.clipPath, a.mmd).SelectMany(m => m.morphs.Keys).Distinct().ToList();
                if (morphs.Count > 0)
                {
                    var entries = MmdMorph.Resolve(rig, morphs, map);
                    var missing = entries.Count(e => e.targets.Count == 0);
                    var fold = new Foldout { text = $"モーフ対応表({entries.Count}件・未対応 {missing}件)", value = missing > 0 };
                    p.Add(fold);
                    var shapes = new List<string> { "(なし)" };
                    shapes.AddRange(MmdMorph.AllShapes(rig).OrderBy(x => x, StringComparer.Ordinal));
                    foreach (var entry in entries.OrderBy(e => e.targets.Count))
                    {
                        var current = entry.targets.Count > 0 ? entry.targets[0].shape : "(なし)";
                        var label = entry.morph + (entry.targets.Count > 1 ? $" (+{entry.targets.Count - 1})" : "");
                        Controls.Dropdown(fold, label, shapes, shapes, current, shape =>
                        {
                            map.morphs.RemoveAll(e => e.morph == entry.morph);
                            var target = new MorphEntry { morph = entry.morph, add = entry.add, priority = entry.priority };
                            if (shape != "(なし)") target.targets.Add(new MorphTarget { shape = shape });
                            map.morphs.Add(target);
                            Save();
                        });
                    }
                    Controls.Note(fold, "複数のBlendShapeの組み合わせや強さは、対応表のJSONを編集すると指定できます。");
                    Controls.Button(fold, "対応表のファイルを開く", () => { map.Save(avatar); EditorUtility.RevealInFinder(MmdMapping.PathFor(avatar)); });
                }
            }

            var bones = new Foldout { text = "ボーン対応表(空欄は自動)", value = false };
            p.Add(bones);
            foreach (var (bone, mmd, _) in MmdRetarget.Defaults)
            {
                if (rig.Bone(bone) == null) continue;
                var name = bone.ToString();
                var field = new TextField($"{name} ← {mmd}") { isDelayed = true, value = map.bones.FirstOrDefault(e => e.human == name)?.mmd ?? "" };
                field.RegisterValueChangedCallback(e =>
                {
                    map.bones.RemoveAll(x => x.human == name);
                    if (!string.IsNullOrWhiteSpace(e.newValue)) map.bones.Add(new BoneEntry { human = name, mmd = e.newValue.Trim() });
                    Save();
                });
                bones.Add(field);
            }
            Controls.Button(bones, "手動の対応をすべて消す", () => { map.bones.Clear(); map.morphs.Clear(); Save(); RebuildDetail(); });
        }
    }
}

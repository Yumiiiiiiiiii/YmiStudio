using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ymi.PhotoStudio
{
    public enum CaptureMode { Full, Transparent, AvatarOnly, BackgroundOnly, ShadowOnly }

    /// <summary>ShotStateをPreview Sceneに反映して描画する。UIに依存しない。</summary>
    public sealed partial class StudioSession : IDisposable
    {
        public ShotState State = new ShotState();
        public readonly List<GameObject> Sources = new List<GameObject>();
        public readonly List<AvatarRig> Rigs = new List<AvatarRig>();
        public readonly List<string> Warnings = new List<string>();
        public Camera Camera { get; private set; }
        public Vector3 CameraTarget { get; private set; }

        Stage stage;
        Builder builder;
        Transform backgroundRoot, propRoot;
        Material backdrop, post, alpha, catcher;
        Mesh scratch, backdropMesh;
        Texture2D imageTexture;
        readonly Light[] lights = new Light[4];      // key, rim, back, top
        readonly List<Vector3> points = new List<Vector3>();
        readonly List<GameObject> floors = new List<GameObject>();
        string backgroundKey = "", propKey = "", imageKey = "";
        bool dirty = true;
        float aspect = 1;

        public bool HasActors => Rigs.Count > 0;

        void EnsureStage()
        {
            if (stage != null && stage.Alive) return;
            stage = new Stage();
            parts.Clear();
            ResetShadowResources();
            builder = new Builder(stage);
            Rigs.Clear();
            backgroundKey = propKey = imageKey = "";
            post = stage.Own(new Material(Shader.Find("Hidden/YmiPhotoStudio/Post")));
            alpha = stage.Own(new Material(Shader.Find("Hidden/YmiPhotoStudio/Alpha")));
            backdrop = stage.Own(new Material(Shader.Find("Hidden/YmiPhotoStudio/Backdrop")));
            catcher = stage.Own(new Material(Shader.Find("Hidden/YmiPhotoStudio/ShadowCatcher")));
            scratch = stage.Own(new Mesh { indexFormat = IndexFormat.UInt32 });

            var camGo = stage.NewObject("camera");
            Camera = camGo.AddComponent<Camera>();
            Camera.enabled = false;
            Camera.scene = stage.Scene;
            Camera.cameraType = CameraType.Game;
            Camera.renderingPath = RenderingPath.Forward;
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.allowHDR = true;
            Camera.useOcclusionCulling = false;

            for (int i = 0; i < lights.Length; i++)
            {
                var go = stage.NewObject("light" + i);
                lights[i] = go.AddComponent<Light>();
                lights[i].type = LightType.Directional;
                lights[i].renderMode = LightRenderMode.ForcePixel;
            }
            dirty = true;
        }

        public void SetActor(int index, GameObject source)
        {
            var error = AvatarRig.Validate(source);
            if (error != null) throw new ArgumentException(error);
            while (Sources.Count <= index) Sources.Add(null);
            while (State.actors.Count <= index)
                State.actors.Add(new ActorState { position = new Vector3(State.actors.Count % 2 == 0 ? -0.28f : 0.28f, 0, 0) });
            Sources[index] = source;
            ClearRigs();
            dirty = true;
        }

        public void RemoveActor(int index)
        {
            if (index < Sources.Count) Sources.RemoveAt(index);
            if (State.actors.Count > 1 && index < State.actors.Count) State.actors.RemoveAt(index);
            ClearRigs();
            dirty = true;
        }

        void ClearRigs()
        {
            ClearParts();
            foreach (var r in Rigs) if (r.Root != null) UnityEngine.Object.DestroyImmediate(r.Root);
            Rigs.Clear();
        }

        /// <summary>ポーズが決まった後の処理: EXメニューの見た目、揺れ物、表示の切り替え。</summary>
        void Settle(int i, GameObject source)
        {
            var rig = Rigs[i];
            var actor = State.actors[i];
            visible.Clear();
            var mirrored = Mirrors.TryGetValue(source, out var mirror);
            if (mirrored) mirror.Apply(rig, actor.runtimeMode, visible);
            PartLocks.Apply(rig, actor);
            rig.ApplyConstraints();
            // 揺れ物はカメラに依存させない(顔の向きの調整は後から一緒に回る)
            if (Driver != null) Driver.Physics(i, rig);
            else PhysSim.Apply(rig, actor.physics, State.wind, PhotoColliders.Shapes(rig, actor.physics));
            foreach (var r in rig.Root.GetComponentsInChildren<Renderer>(true))
                r.enabled = PartLocks.Visible(actor, rig, r) ?? !actor.hiddenRenderers.Contains(r.name) && (actor.shownRenderers.Contains(r.name)
                    || (visible.TryGetValue(r, out var live) ? live : !actor.exHidden.Contains(r.name) && (actor.exShown.Contains(r.name) || !rig.HiddenByDefault.Contains(r))));
            if (mirrored) SyncOriginals(i);
            // 自由カメラの動画では構図計算が要らないので、重い頂点収集を省く
            if (Driver == null || !State.camera.free) rig.CollectPoints(points, scratch);
        }

        public void MarkDirty() => dirty = true;
        /// <summary>一時的に別の状態を描いた後、今の設定の姿勢へすぐ戻す。</summary>
        public void Reapply() => Apply(aspect);
        public UnityEngine.SceneManagement.Scene PreviewScene => stage != null && stage.Alive ? stage.Scene : default;

        /// <summary>撮影元(Template)ごとの、実行中の見た目の写し元。</summary>
        public readonly Dictionary<GameObject, AppearanceMirror> Mirrors = new Dictionary<GameObject, AppearanceMirror>();
        readonly Dictionary<Renderer, bool> visible = new Dictionary<Renderer, bool>();

        /// <summary>動画の描画中だけ設定する。null のときは写真と同じ解き方。</summary>
        public IFrameDriver Driver;

        public void Apply(float viewAspect)
        {
            EnsureStage();
            if (!Mathf.Approximately(viewAspect, aspect)) { aspect = viewAspect; dirty = true; }
            var sources = EnsureRigs();
            if (!dirty) return;
            dirty = false;
            SolvePoses();
            Finish(sources);
        }

        List<GameObject> EnsureRigs()
        {
            EnsureStage();
            var sources = Sources.Where(s => s != null).ToList();
            NormalizeActors(State, sources.Count);
            if (Rigs.Count != sources.Count)
            {
                ClearRigs();
                Warnings.Clear();
                foreach (var s in sources)
                {
                    var rig = AvatarRig.Create(stage, s);
                    Rigs.Add(rig);
                    Warnings.AddRange(rig.Warnings.Except(Warnings));
                    foreach (var r in rig.Root.GetComponentsInChildren<Renderer>(true)) r.lightProbeUsage = LightProbeUsage.Off;
                }
                CollectParts();
                propKey = "";
                dirty = true;
            }
            return sources;
        }

        /// <summary>姿勢・表情・接触・視線だけを解く。描画しない物理の焼き込みにも使う。</summary>
        public void Solve()
        {
            EnsureRigs();
            SolvePoses();
            dirty = true;
        }

        void SolvePoses()
        {
            for (int i = 0; i < Rigs.Count; i++)
            {
                var rig = Rigs[i];
                var actor = State.actors[i];
                if (Driver != null) Driver.Pose(i, rig, actor);
                else PoseSolver.Apply(rig, actor, PoseLibrary.Get(actor.poseId));
                FaceController.Apply(rig, actor);
                Driver?.Face(i, rig, actor);
            }
            // ロックした部位は接触を解く前にも戻す(相手の手がロック後の位置を向くように)
            for (int i = 0; i < Rigs.Count; i++) PartLocks.Apply(Rigs[i], State.actors[i]);
            // 2人の接触と視線は、両方のポーズが決まってから解く。揺れ物と表示はその後
            DuoSolver.Apply(Rigs, State);
            // 動画では視線を揺れ物より先に決める(顔を向けた動きで髪が揺れる)
            if (Driver != null && Rigs.Count > 0 && State.camera.free)
            {
                Camera.transform.position = State.camera.position;
                for (int i = 0; i < Rigs.Count; i++) { ApplyLook(Rigs[i], State.actors[i]); PartLocks.Apply(Rigs[i], State.actors[i]); }
            }
        }

        void Finish(List<GameObject> sources)
        {
            points.Clear();
            for (int i = 0; i < Rigs.Count; i++) Settle(i, sources[i]);
            ApplyLooks();
            ApplyBackground();
            ApplyProps();
            if (Rigs.Count > 0)
            {
                PlaceProps();
                AddTallPropPoints();
                CameraTarget = Framing.Place(Camera, State.camera, Rigs, points, aspect);
                if (Driver == null || !State.camera.free)
                    for (int i = 0; i < Rigs.Count; i++) { ApplyLook(Rigs[i], State.actors[i]); PartLocks.Apply(Rigs[i], State.actors[i]); }
                PlaceProps();
                foreach (var rig in Rigs) rig.ApplyConstraints();
                // 動画でカメラが回り込んでも背景布の裏が映らないように、カメラの向きへ合わせる(部屋の壁などは固定)
                var turn = Driver != null && State.camera.free
                    ? Quaternion.Euler(0, Mathf.DeltaAngle(180, Camera.transform.eulerAngles.y), 0) : Quaternion.identity;
                foreach (var f in floors) if (f != null && f.name == "cyclorama") f.transform.localRotation = turn;
            }
            else
            {
                Camera.transform.SetPositionAndRotation(new Vector3(0, 1, 4), Quaternion.Euler(0, 180, 0));
                Camera.fieldOfView = 24;
                Camera.aspect = aspect;
            }
            ApplyLights();
        }

        /// <summary>アバター数に対して不足している ActorState を補う。</summary>
        public static void NormalizeActors(ShotState state, int count)
        {
            while (state.actors.Count < Mathf.Max(1, count))
            {
                var i = state.actors.Count;
                state.actors.Add(new ActorState { position = new Vector3(i == 0 ? 0 : 0.28f, 0, 0) });
                if (i == 1 && state.actors[0].position == Vector3.zero) state.actors[0].position = new Vector3(-0.28f, 0, 0);
            }
        }

        readonly List<(Transform holder, int actor, int prop, bool seat)> placed = new List<(Transform, int, int, bool)>();

        /// <summary>小物の位置は姿勢と視線が決まった後で毎回合わせる。</summary>
        void PlaceProps()
        {
            foreach (var (holder, index, propIndex, seat) in placed)
            {
                if (holder == null || index >= Rigs.Count) continue;
                var rig = Rigs[index];
                var actor = State.actors[index];
                var rotation = Quaternion.Euler(0, actor.yaw, 0);
                if (seat)
                {
                    var hips = rig.Bone(HumanBodyBones.Hips).position;
                    holder.SetPositionAndRotation(new Vector3(hips.x, 0, hips.z), rotation);
                    continue;
                }
                if (propIndex >= actor.props.Count) continue;
                var p = actor.props[propIndex];
                var def = PropLibrary.Get(p.id);
                if (def == null) continue;
                var scale = rig.Height / 1.35f;
                if (def.furniture)
                {
                    holder.SetPositionAndRotation(actor.position + rotation * p.position, rotation * Quaternion.Euler(p.euler));
                    continue;
                }
                var anchor = actor.position;
                var follow = Quaternion.identity;
                if (p.attach == PropAttach.BothHands)
                    anchor = (Palm(rig, false) + Palm(rig, true)) * 0.5f;
                else if (p.attach == (int)HumanBodyBones.LeftHand) anchor = Palm(rig, false);
                else if (p.attach == (int)HumanBodyBones.RightHand) anchor = Palm(rig, true);
                else if (p.attach >= 0 && rig.Bone((HumanBodyBones)p.attach) != null)
                {
                    var bone = rig.Bone((HumanBodyBones)p.attach);
                    anchor = bone.position;
                    // 眼鏡などは顔の向きに合わせて回す
                    if (p.attach == (int)HumanBodyBones.Head)
                        follow = bone.rotation * Quaternion.Inverse(rig.Root.transform.rotation * rig.HeadRest);
                }
                holder.SetPositionAndRotation(anchor + follow * (rotation * (p.position * scale)), follow * rotation * Quaternion.Euler(p.euler));
            }
        }

        void ApplyLook(AvatarRig rig, ActorState actor)
        {
            // 相手や指定点を見る場合は、接触を解く前に DuoSolver で済んでいる
            if (actor.gaze != GazeMode.Camera) return;
            // 頭に手が触れている間は、手が外れないように頭の回転を控える
            var touched = State.contacts.Any(c => c.Active(State) && c.point.IsHead() && State.actors[1 - c.actor] == actor);
            DuoSolver.Look(rig, actor, Camera.transform.position, actor.headToCamera * (touched ? 0.3f : 1f), 28, true);
        }

        static Color LightColor(LightState l) => l.color * Mathf.CorrelatedColorTemperatureToRGB(l.temperature);

        Vector3 LightDirection(LightState l)
        {
            // 実際のカメラの向きを基準にする(自由カメラでも照明の当たり方が同じになる)
            var yaw = (l.world ? l.yaw : l.yaw - Mathf.DeltaAngle(180, Camera.transform.eulerAngles.y)) * Mathf.Deg2Rad;
            var pitch = l.pitch * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
        }

        void ApplyLights()
        {
            var l = State.lighting;
            var states = new[] { l.key, l.rim, l.back, l.top };
            for (int i = 0; i < lights.Length; i++)
            {
                var s = states[i];
                var light = lights[i];
                light.enabled = s.enabled && s.intensity > 0;
                light.intensity = s.intensity;
                light.color = LightColor(s);
                light.transform.rotation = Quaternion.LookRotation(-LightDirection(s));
                var sh = State.shadow;
                light.shadows = s.shadows && State.background.shadow && sh.strength > 0 ? (sh.soft ? LightShadows.Soft : LightShadows.Hard) : LightShadows.None;
                light.shadowStrength = Mathf.Clamp01(s.shadowStrength * sh.strength);
                light.shadowCustomResolution = Mathf.Clamp(sh.resolution, 256, 8192);
                light.shadowBias = sh.bias;
                light.shadowNormalBias = sh.normalBias;
            }
        }

        SphericalHarmonicsL2 Ambient()
        {
            var l = State.lighting;
            var sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight(l.ambient.linear * State.shadow.ambient);
            if (l.fill.enabled) sh.AddDirectionalLight(LightDirection(l.fill), LightColor(l.fill).linear, l.fill.intensity * 0.6f * State.shadow.indirect);
            return sh;
        }

        void ApplyBackground()
        {
            var s = State.background;
            var def = BackgroundLibrary.Get(s.id);
            var key = $"{s.id}|{s.overrideColors}|{s.floor}";
            if (key != backgroundKey)
            {
                backgroundKey = key;
                if (backgroundRoot != null) UnityEngine.Object.DestroyImmediate(backgroundRoot.gameObject);
                floors.Clear();
                backgroundRoot = stage.NewObject("background").transform;
                builder.Seed(StableHash(def.id));
                if (!def.transparent)
                {
                    if (backdropMesh == null) backdropMesh = builder.Sphere();
                    builder.Object("backdrop", backgroundRoot, backdropMesh, backdrop, Vector3.zero, Vector3.one * 120, null, false)
                        .GetComponent<Renderer>().receiveShadows = false;
                    if (!s.overrideColors) def.build?.Invoke(builder, backgroundRoot, def);
                }
                foreach (Transform t in backgroundRoot)
                    if (t.name == "floor" || t.name == "cyclorama" || t.name == "sand" || t.name == "sea") floors.Add(t.gameObject);
                // 床のない背景には影だけを受ける床を敷く
                if (floors.Count == 0 && s.floor)
                    floors.Add(builder.Object("catcher", backgroundRoot, builder.Plane(), catcher, new Vector3(0, 0.001f, 0), Vector3.one * 6, null, false));
                foreach (var f in floors) f.SetActive(s.floor);
            }
            catcher.SetFloat("_Strength", s.shadow ? 0.5f : 0f);

            var c1 = s.overrideColors ? s.color1 : def.c1;
            var c2 = s.overrideColors ? Color.Lerp(s.color1, s.color2, 0.5f) : def.c2;
            var c3 = s.overrideColors ? s.color2 : def.c3;
            backdrop.SetColor("_Color1", c1);
            backdrop.SetColor("_Color2", c2);
            backdrop.SetColor("_Color3", c3);
            backdrop.SetColor("_Accent", def.accent);
            backdrop.SetFloat("_Mode", s.overrideColors && def.mode != 7 ? 0 : def.mode);
            backdrop.SetFloat("_Amount", def.amount);
            backdrop.SetFloat("_Brightness", s.brightness);
            backdrop.SetFloat("_Yaw", s.yaw * Mathf.Deg2Rad);
            backdrop.SetFloat("_ImageZoom", s.imageZoom);
            backdrop.SetVector("_ImageOffset", s.imageOffset);
            if (def.mode == 7 && s.imagePath != imageKey)
            {
                imageKey = s.imagePath;
                if (imageTexture != null) stage.Release(imageTexture);
                imageTexture = null;
                if (System.IO.File.Exists(s.imagePath))
                {
                    imageTexture = stage.Own(new Texture2D(2, 2, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp });
                    imageTexture.LoadImage(System.IO.File.ReadAllBytes(s.imagePath));
                }
            }
            var tex = imageTexture != null ? imageTexture : Texture2D.grayTexture;
            backdrop.SetTexture("_MainTex", tex);
            backdrop.SetFloat("_ImageAspect", tex.width / (float)tex.height);
        }

        static int StableHash(string s)
        {
            int h = 17;
            foreach (var c in s) h = h * 31 + c;
            return h;
        }

        /// <summary>傘や風船は全身構図で切れないように枠の計算へ含める。</summary>
        void AddTallPropPoints()
        {
            if (propRoot == null) return;
            foreach (Transform holder in propRoot)
            {
                if (holder.name != "umbrella" && holder.name != "balloon") continue;
                foreach (var r in holder.GetComponentsInChildren<MeshRenderer>())
                {
                    var bounds = r.bounds;
                    // 斜めから見ても幅が分かるように8頂点すべてを使う
                    for (int c = 0; c < 8; c++)
                        points.Add(bounds.center + Vector3.Scale(bounds.extents,
                            new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1)));
                }
            }
        }

        void ApplyProps()
        {
            var key = Rigs.Count + ";" + string.Join(";", State.actors.Select(x => string.Join(",", x.props.Select(p => p.id + p.scale)) + x.poseId));
            if (propRoot != null && key == propKey) return;
            propKey = key;
            if (propRoot != null) UnityEngine.Object.DestroyImmediate(propRoot.gameObject);
            propRoot = stage.NewObject("props").transform;
            placed.Clear();
            builder.Seed(5);
            for (int i = 0; i < Rigs.Count; i++)
            {
                var rig = Rigs[i];
                var actor = State.actors[i];
                var pose = PoseLibrary.Get(actor.poseId);
                var scale = rig.Height / 1.35f;

                if (pose.seatHeight >= 0 && actor.poseId != "user" && actor.poseId != "clip")
                {
                    var furniture = pose.prop != null && PropLibrary.Get(pose.prop)?.furniture == true ? pose.prop : null;
                    if (furniture != null)
                    {
                        var holder = stage.NewObject("seat", propRoot).transform;
                        var seat = pose.seatHeight * rig.LegLength;
                        if (furniture == "table")
                        {
                            PropLibrary.BuildFurniture(builder, holder, "stool", seat);
                            PropLibrary.BuildFurniture(builder, holder, "table", seat + rig.Height * 0.16f);
                        }
                        else PropLibrary.BuildFurniture(builder, holder, furniture, seat);
                        placed.Add((holder, i, -1, true));
                    }
                }

                for (int k = 0; k < actor.props.Count; k++)
                {
                    var p = actor.props[k];
                    var def = PropLibrary.Get(p.id);
                    if (def == null) continue;
                    var holder = stage.NewObject(def.id, propRoot).transform;
                    holder.localScale = Vector3.one * p.scale * scale;
                    // 家具は原点で組み立ててから PlaceProps で移動する
                    if (def.furniture) PropLibrary.BuildFurniture(builder, holder, def.id, 0.4f);
                    else def.build(builder, holder);
                    placed.Add((holder, i, k, false));
                }
            }
        }

        public static Vector3 Palm(AvatarRig rig, bool right)
        {
            var hand = rig.Bone(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            var finger = rig.Bone(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
            return finger != null ? Vector3.Lerp(hand.position, finger.position, 0.9f) : hand.position;
        }

        public void Dispose()
        {
            Rigs.Clear();
            parts.Clear();
            ResetShadowResources();
            stage?.Dispose();
            stage = null;
            placed.Clear();
            Camera = null;
            backgroundRoot = propRoot = null;
            backdropMesh = null;
            imageTexture = null;
            dirty = true;
        }
    }

    public static class PropAttach
    {
        public const int World = -1;
        public const int BothHands = -2;
    }
}

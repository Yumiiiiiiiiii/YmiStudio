using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>
    /// 動画の1フレームを解いて描く。写真用とは別の StudioSession を使う。
    /// 揺れ物は固定60Hzで焼き込み、描画はその回転を読むだけにする。
    /// </summary>
    public sealed partial class VideoEngine : IFrameDriver, IDisposable
    {
        const int Preroll = 120;                // 開始前に2秒動かして落ち着かせる

        public VideoProject Project { get; private set; }
        public StudioSession Session { get; private set; } = new StudioSession();
        public FrameInfo Info { get; private set; }
        /// <summary>Play Mode中のEX値の反映など。評価の直後、解決の前に呼ぶ。</summary>
        public Action<FrameInfo> Prepared;

        string baseJson;
        bool baking;

        sealed class Bake
        {
            public PhysSim.Runner runner = new PhysSim.Runner();
            public List<Transform> bones;
            public readonly List<Quaternion[]> ticks = new List<Quaternion[]>();
        }
        Bake[] bakes;
        int nextTick = -Preroll;

        public void SetProject(VideoProject project, IEnumerable<GameObject> sources)
        {
            Project = project;
            var list = sources.Where(s => s != null).ToList();
            if (!Session.Sources.SequenceEqual(list)) { Session.Dispose(); Session = new StudioSession(); Session.Sources.AddRange(list); }
            Session.Driver = this;
            Invalidate();
        }

        /// <summary>プロジェクトを編集したら呼ぶ。物理は焼き直しになる。</summary>
        public void Invalidate()
        {
            StudioSession.NormalizeActors(Project.baseState, Session.Sources.Count);
            var state = JsonUtility.FromJson<ShotState>(JsonUtility.ToJson(Project.baseState));
            state.camera.free = true;
            state.post.autoExposure = false;
            state.contacts.Clear();
            baseJson = JsonUtility.ToJson(state);
            bakes = null;
            nextTick = -Preroll;
            exposure = Project.exposure.x > 0 ? (Vector2?)Project.exposure : null;
        }

        void Solve(double frame)
        {
            Info = Evaluator.Evaluate(Project, frame, baseJson);
            Session.State = Info.state;
            Prepared?.Invoke(Info);
        }

        // 途中からオンにする場合もあるので、今の時刻ではなくプロジェクト全体で判断する
        bool NeedsPhysics => Project.baseState.actors.Take(Session.Sources.Count).Any(a => a.physics.enabled || a.physics.chains.Count > 0)
            || Project.tracks.Any(t => t.channel == "physicsOn" && !t.muted && t.keys.Any(k => k.v != null && k.v.Length > 0 && k.v[0] > 0.5f));

        /// <summary>指定の秒まで揺れ物を焼き込む。時間切れなら false(続きは次の呼び出し)。</summary>
        public bool BakeTo(double seconds, double budgetMs = double.MaxValue)
        {
            var target = (int)Math.Ceiling(Math.Max(0, seconds) * PhysSim.Runner.Rate) + 1;
            if (nextTick > target) return true;
            var watch = Stopwatch.StartNew();
            baking = true;
            var prepared = Prepared; Prepared = null;
            try
            {
                while (nextTick <= target)
                {
                    var time = Math.Max(0, nextTick) / (double)PhysSim.Runner.Rate;
                    Solve(time * Project.Fps);
                    if (!NeedsPhysics) { bakes = null; nextTick = int.MaxValue; return true; }
                    Session.Solve();
                    if (bakes == null)
                    {
                        bakes = Session.Rigs.Select(r => new Bake { bones = PhysSim.Runner.Bones(r.Physics) }).ToArray();
                    }
                    for (int i = 0; i < bakes.Length; i++)
                    {
                        var rig = Session.Rigs[i];
                        var actor = Session.State.actors[i];
                        var bake = bakes[i];
                        bake.runner.Step(rig.Root.transform, rig.Physics, actor.physics, Session.State.wind,
                            PhotoColliders.Shapes(rig, actor.physics), (nextTick + Preroll) / PhysSim.Runner.Rate);
                        if (nextTick >= 0) bake.ticks.Add(bake.bones.Select(b => b.localRotation).ToArray());
                    }
                    nextTick++;
                    if (watch.Elapsed.TotalMilliseconds > budgetMs) return false;
                }
                return true;
            }
            finally { baking = false; Prepared = prepared; }
        }

        public float BakedSeconds => bakes == null ? 0 : bakes.Length == 0 ? 0 : bakes[0].ticks.Count / PhysSim.Runner.Rate;

        /// <summary>frame の状態を作る(描画はしない)。</summary>
        public void Prepare(double frame)
        {
            Solve(frame);
            Session.MarkDirty();
        }

        // ---- IFrameDriver ----

        public void Physics(int actor, AvatarRig rig)
        {
            if (baking || bakes == null || actor >= bakes.Length) return;
            var bake = bakes[actor];
            if (bake.ticks.Count == 0) return;
            var at = Info.seconds * PhysSim.Runner.Rate;
            var i = Mathf.Clamp((int)Math.Floor(at), 0, bake.ticks.Count - 1);
            var j = Mathf.Min(i + 1, bake.ticks.Count - 1);
            var t = Mathf.Clamp01((float)(at - i));
            for (int b = 0; b < bake.bones.Count; b++)
                if (bake.bones[b] != null) bake.bones[b].localRotation = Quaternion.Slerp(bake.ticks[i][b], bake.ticks[j][b], t);
        }

        public void Pose(int actor, AvatarRig rig, ActorState state)
        {
            var use = Info.current[actor];
            if (use.clip == null) { PoseSolver.Apply(rig, state, PoseLibrary.Get(state.poseId)); AutoBody(actor, rig); return; }
            if (Info.previous[actor].clip != null && Info.blend[actor] < 1)
            {
                Single(rig, state, Info.previous[actor]);
                var a = BoneSnapshot.Take(rig);
                Single(rig, state, use);
                var b = BoneSnapshot.Take(rig);
                BoneSnapshot.Blend(rig, a, b, Info.blend[actor], true);
                if (use.clip.parts != "all") { BoneSnapshot.Blend(rig, a, a, 0, false); Overlay(rig, b, use.clip.parts, Info.blend[actor]); }
            }
            else Single(rig, state, use);
            AutoBody(actor, rig);
        }

        void Single(AvatarRig rig, ActorState state, ClipUse use)
        {
            var clip = use.clip;
            var local = use.seconds;
            var length = Math.Max(1.0 / Project.Fps, Project.Time(clip.length));
            var time = clip.loop && clip.kind != "motion" ? local % length : local;
            BoneSnapshot neutral = null;
            if (clip.strength < 0.999f || clip.parts != "all")
            {
                state.poseId = PoseLibrary.MotionBase;
                state.mirror = clip.mirror;
                PoseSolver.Apply(rig, state, PoseLibrary.Get(PoseLibrary.MotionBase));
                neutral = BoneSnapshot.Take(rig);
            }
            state.mirror = clip.mirror;
            switch (clip.kind)
            {
                case "motion":
                    MotionLibrary.Apply(rig, state, clip.id, (float)time, clip.loop);
                    break;
                case "anim":
                    state.poseId = "clip"; state.clipPath = clip.id; state.clipTime = (float)time;
                    PoseSolver.Apply(rig, state, PoseLibrary.Get(PoseLibrary.MotionBase));
                    break;
                case Mmd.MmdPlayer.PoseId:
                    state.poseId = Mmd.MmdPlayer.PoseId; state.clipPath = clip.id; state.clipTime = (float)time; state.mmd = clip.mmd;
                    PoseSolver.Apply(rig, state, PoseLibrary.Get(PoseLibrary.MotionBase));
                    break;
                case "user":
                    state.poseId = "user"; state.userPose = clip.userPose;
                    PoseSolver.Apply(rig, state, PoseLibrary.Get(PoseLibrary.MotionBase));
                    break;
                default:
                    state.poseId = clip.id;
                    PoseSolver.Apply(rig, state, PoseLibrary.Get(clip.id));
                    break;
            }
            if (neutral == null) return;
            var full = BoneSnapshot.Take(rig);
            if (clip.parts == "all") BoneSnapshot.Blend(rig, neutral, full, Mathf.Clamp01(clip.strength), true);
            else { BoneSnapshot.Blend(rig, neutral, neutral, 0, false); Overlay(rig, full, clip.parts, Mathf.Clamp01(clip.strength)); }
        }

        static bool InPart(HumanBodyBones b, string part)
        {
            var n = b.ToString();
            var finger = n.EndsWith("Proximal") || n.EndsWith("Intermediate") || n.EndsWith("Distal");
            var arm = finger || n.Contains("Arm") || n.Contains("Hand") || n.Contains("Shoulder");
            switch (part)
            {
                case "arms": return arm;
                case "head": return b == HumanBodyBones.Head || b == HumanBodyBones.Neck;
                case "legs": return n.Contains("Leg") || n.Contains("Foot") || n.Contains("Toes");
                case "upper": return arm || b == HumanBodyBones.Head || b == HumanBodyBones.Neck || n.Contains("Spine") || n.Contains("Chest");
                default: return true;
            }
        }

        static void Overlay(AvatarRig rig, BoneSnapshot from, string part, float weight)
        {
            for (int i = 0; i < from.rotations.Length; i++)
            {
                var t = rig.Bone((HumanBodyBones)i);
                if (t != null && InPart((HumanBodyBones)i, part)) t.localRotation = Quaternion.Slerp(t.localRotation, from.rotations[i], weight);
            }
        }

        // ---- 自動の細かい動き(時刻とseedだけで決まる) ----

        float Noise(AutoMotion auto, float channel) =>
            Mathf.PerlinNoise((float)(Info.seconds * 0.35 * auto.speed), auto.seed * 7.13f + channel) * 2 - 1;

        void AutoBody(int actor, AvatarRig rig)
        {
            var auto = Project.Auto(actor);
            var k = auto.strength;
            // MMDモーションには呼吸や揺れが含まれるので、自動の動きは重ねない
            if (k <= 0 || Info.current[actor].clip?.kind == Mmd.MmdPlayer.PoseId) return;
            var root = rig.Root.transform;
            // 演技モーションは呼吸・肩・揺れ・首を自分で持つので、二重にしない
            var performed = Info.current[actor].clip?.kind == "motion" && MotionLibrary.Get(Info.current[actor].clip.id).perform != null;
            if (performed)
            {
                auto = JsonUtility.FromJson<AutoMotion>(JsonUtility.ToJson(auto));
                auto.breath = auto.shoulders = auto.sway = auto.head = auto.fingers = false;
            }
            void Turn(HumanBodyBones bone, Vector3 axis, float degrees)
            {
                var t = rig.Bone(bone);
                if (t != null) t.rotation = Quaternion.AngleAxis(degrees, root.rotation * axis) * t.rotation;
            }
            var breath = Mathf.Sin((float)(Info.seconds * Math.PI * 2 * 0.27 * auto.speed) + auto.seed);
            if (auto.breath) Turn(HumanBodyBones.Chest, Vector3.right, -breath * 1.1f * k);
            if (auto.shoulders)
            {
                Turn(HumanBodyBones.LeftShoulder, Vector3.forward, -(breath + 1) * 0.8f * k);
                Turn(HumanBodyBones.RightShoulder, Vector3.forward, (breath + 1) * 0.8f * k);
            }
            if (auto.sway) Turn(HumanBodyBones.Spine, Vector3.forward, Noise(auto, 1) * 2.2f * k);
            if (auto.head)
            {
                Turn(HumanBodyBones.Head, Vector3.forward, Noise(auto, 2) * 2.5f * k * auto.randomness * 2);
                Turn(HumanBodyBones.Head, Vector3.up, Noise(auto, 3) * 2.5f * k * auto.randomness * 2);
            }
            if (auto.fingers)
                for (var b = HumanBodyBones.LeftThumbProximal; b <= HumanBodyBones.RightLittleDistal; b += 3)
                    Turn(b, Vector3.forward, Noise(auto, 10 + (int)b * 0.31f) * 3f * k);
            if (auto.eyes && actor < Info.state.actors.Count)
            {
                var state = Info.state.actors[actor];
                state.eyeYaw += Noise(auto, 4) * 3f * k;
                state.eyePitch += Noise(auto, 5) * 1.5f * k;
            }
        }

        static float Hash(int a, int b)
        {
            var h = unchecked((uint)(a * 374761393 + b * 668265263));
            h = (h ^ (h >> 13)) * 1274126177u;
            return (h & 0xffffff) / 16777216f;
        }

        /// <summary>まばたきの閉じ具合 0..1。</summary>
        public static float Blink(double seconds, AutoMotion auto)
        {
            var interval = 3.5 / Math.Max(0.2, auto.frequency);
            var slot = (int)Math.Floor(seconds / interval);
            var at = (slot + 0.15 + 0.7 * Hash(auto.seed, slot) * Math.Max(0.1f, auto.randomness)) * interval;
            var d = Math.Abs(seconds - at) / 0.09;
            return d >= 1 ? 0 : (float)(1 - d * d);
        }

        public void Face(int actor, AvatarRig rig, ActorState state)
        {
            var face = rig.Face;
            if (face == null || face.sharedMesh == null) return;
            var mesh = face.sharedMesh;
            var (previous, t) = Info.face[actor];
            if (!string.IsNullOrEmpty(previous) && t < 1)
            {
                var now = Enumerable.Range(0, mesh.blendShapeCount).Select(face.GetBlendShapeWeight).ToArray();
                var copy = JsonUtility.FromJson<ActorState>(JsonUtility.ToJson(state));
                copy.expressionId = previous;
                FaceController.Apply(rig, copy);
                for (int i = 0; i < now.Length; i++) face.SetBlendShapeWeight(i, Mathf.Lerp(face.GetBlendShapeWeight(i), now[i], t));
            }
            var auto = Project.Auto(actor);
            var names = FaceController.ShapeNames(rig);
            void Add(string slot, float weight)
            {
                if (weight <= 0.001f) return;
                var def = new ExpressionDef { id = slot, slots = new[] { (slot, weight) } };
                foreach (var pair in FaceController.Resolve(def, names))
                {
                    var i = mesh.GetBlendShapeIndex(pair.Key);
                    if (i >= 0) face.SetBlendShapeWeight(i, Mathf.Max(face.GetBlendShapeWeight(i), pair.Value));
                }
            }
            var clip = Info.current[actor].clip;
            var mmd = clip?.kind == Mmd.MmdPlayer.PoseId;
            if (mmd && Mmd.MmdPlayer.HasMorphs(clip.id, clip.mmd)) { if (Mmd.MmdPlayer.HasMouth(clip.id, clip.mmd)) return; auto = new AutoMotion { blink = false, face = false }; }
            if (auto.blink) Add("blink", Blink(Info.seconds, auto) * 100);
            if (auto.face) Add("mouthSmile", (Noise(auto, 6) + 1) * 8 * auto.strength);
            foreach (var item in Project.audio)
            {
                if (item.mute || item.lipActor != actor) continue;
                var (slot, weight) = VideoAudio.Mouth(item, Info.seconds);
                if (slot != null) Add(slot, weight * 100 * item.lipStrength);
            }
        }

        public void Dispose()
        {
            DisposeEffects();
            Session.Dispose();
        }
    }
}

using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Ymi.PhotoStudio.Tests
{
    public class MotionTests
    {
        static void WithRig(System.Action<AvatarRig, ActorState> body)
        {
            var go = Mannequin.Create("TestMannequin");
            try
            {
                using (var session = new StudioSession())
                {
                    session.SetActor(0, go);
                    session.State.actors[0].position = Vector3.zero;
                    session.Solve();
                    body(session.Rigs[0], session.State.actors[0]);
                }
            }
            finally { Object.DestroyImmediate(go); }
        }

        static ActorState Copy(ActorState a) => JsonUtility.FromJson<ActorState>(JsonUtility.ToJson(a));

        static Quaternion[] Solve(AvatarRig rig, ActorState actor, string id, float t)
        {
            MotionLibrary.Apply(rig, Copy(actor), id, t, false);
            return new[]
            {
                HumanBodyBones.Chest, HumanBodyBones.Head, HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm,
                HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftHand,
            }.Where(b => rig.Bone(b) != null).Select(b => rig.Bone(b).localRotation).ToArray();
        }

        static float Degrees(Quaternion a, Quaternion b)
        {
            var d = Quaternion.Inverse(a) * b;
            return 2 * Mathf.Atan2(new Vector3(d.x, d.y, d.z).magnitude, Mathf.Abs(d.w)) * Mathf.Rad2Deg;
        }

        [Test]
        public void CurvePassesKeysAndHolds()
        {
            var c = new Curve1(0, 0, 1, 10, 2, 10, 3, -5);
            Assert.AreEqual(0f, c.At(-1));
            Assert.AreEqual(10f, c.At(1), 1e-4f);
            Assert.AreEqual(10f, c.At(1.5f), 1e-4f, "同じ値の区間は止まる");
            Assert.AreEqual(-5f, c.At(9));
            for (float t = 0; t <= 2; t += 0.01f) Assert.That(c.At(t), Is.InRange(-0.001f, 10.001f), "行き過ぎない");
        }

        [Test]
        public void WaveHasNoJumpsAndEndsAtRest() => WithRig((rig, actor) =>
        {
            foreach (var mirror in new[] { false, true })
            {
                actor.mirror = mirror;
                var motion = MotionLibrary.Get("wave_hand");
                Assert.AreEqual(4f, motion.length, "保存済みの動画と同じ長さ");
                var first = Solve(rig, actor, "wave_hand", 0);
                var previous = first;
                var fore = Vector3.Distance(rig.Bone(HumanBodyBones.RightLowerArm).position, rig.Bone(HumanBodyBones.RightHand).position);
                for (int i = 1; i <= 480; i++)
                {
                    var now = Solve(rig, actor, "wave_hand", i / 120f);
                    for (int b = 0; b < now.Length; b++)
                        Assert.Less(Degrees(previous[b], now[b]), 8f, $"mirror={mirror} t={i / 120f:0.000} bone={b}");
                    previous = now;
                    Assert.AreEqual(fore, Vector3.Distance(rig.Bone(HumanBodyBones.RightLowerArm).position, rig.Bone(HumanBodyBones.RightHand).position), 1e-4f);
                }
                for (int b = 0; b < first.Length; b++) Assert.Less(Degrees(first[b], previous[b]), 0.5f, "立ち姿へ戻る");
            }
        });

        [Test]
        public void WaveDoesNotDependOnEvaluationOrder() => WithRig((rig, actor) =>
        {
            var alone = Solve(rig, actor, "wave_hand", 1.7f);
            Solve(rig, actor, "wave_hand", 3.9f);
            Solve(rig, actor, "wave_hand", 0.5f);
            var after = Solve(rig, actor, "wave_hand", 1.7f);
            for (int b = 0; b < alone.Length; b++) Assert.Less(Degrees(alone[b], after[b]), 0.01f);
        });

        [Test]
        public void WaveRaisesTheHandAboveTheElbow() => WithRig((rig, actor) =>
        {
            Solve(rig, actor, "wave_hand", 1.9f);
            Assert.Greater(rig.Bone(HumanBodyBones.RightHand).position.y, rig.Bone(HumanBodyBones.RightLowerArm).position.y + 0.1f);
        });

        [Test]
        public void EveryPerformanceIsContinuousAndLoopsWhenIdle() => WithRig((rig, actor) =>
        {
            foreach (var motion in MotionLibrary.All.Where(m => m.perform != null))
            {
                var first = Solve(rig, actor, motion.id, 0);
                var previous = first;
                var feet = rig.Bone(HumanBodyBones.LeftFoot).position;
                for (float t = 1 / 60f; t < motion.length; t += 1 / 60f)
                {
                    var now = Solve(rig, actor, motion.id, t);
                    for (int b = 0; b < now.Length; b++) Assert.Less(Degrees(previous[b], now[b]), 16f, $"{motion.id} t={t:0.00} bone={b}");
                    Assert.Less(Vector3.Distance(feet, rig.Bone(HumanBodyBones.LeftFoot).position), 0.01f, motion.id + " 足が滑る");
                    previous = now;
                }
                // 振り返りは背けた姿勢から始まるので、始めと終わりは一致しない
                if (motion.id == "wave_turn") continue;
                var last = Solve(rig, actor, motion.id, motion.length);
                for (int b = 0; b < first.Length; b++) Assert.Less(Degrees(first[b], last[b]), 0.6f, $"{motion.id} 始めと終わり bone={b}");
            }
        });
    }
}

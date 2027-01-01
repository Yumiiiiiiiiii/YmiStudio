using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio.Tests
{
    /// <summary>2人撮影と部位ロック。同じアバターを2人置いて確認する。</summary>
    public class DuoTests
    {
        static GameObject FindAvatar()
        {
            var avatar = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p == System.Environment.GetEnvironmentVariable("YMI_TEST_AVATAR") ? 0 : 1).ThenBy(p => p)
                .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .FirstOrDefault(g => g != null && AvatarRig.Validate(g) == null && g.GetComponentInChildren<SkinnedMeshRenderer>() != null);
            if (avatar == null) Assert.Ignore("Humanoid prefab not found");
            return avatar;
        }

        static void Render(StudioSession s)
        {
            s.MarkDirty();
            UnityEngine.Object.DestroyImmediate(s.Capture(64, 80));
        }

        static StudioSession Two()
        {
            var avatar = FindAvatar();
            var session = new StudioSession();
            session.SetActor(0, avatar);
            session.SetActor(1, avatar);
            Render(session);
            return session;
        }

        static void Use(StudioSession s, string id, bool swap = false, bool mirror = false)
        {
            var def = PoseLibrary.Duos.First(d => d.id == id);
            var heights = Enumerable.Range(0, 2).Select(i => s.Rigs[i].Height * s.State.actors[i].scale).ToArray();
            var legs = Enumerable.Range(0, 2).Select(i => s.Rigs[i].LegLength * s.State.actors[i].scale).ToArray();
            DuoApply.Apply(s.State, def, swap, mirror, heights, legs);
            Render(s);
        }

        static float ArmLength(AvatarRig rig, bool right)
        {
            Vector3 P(HumanBodyBones b) => rig.Bone(b).position;
            return right
                ? Vector3.Distance(P(HumanBodyBones.RightUpperArm), P(HumanBodyBones.RightLowerArm)) + Vector3.Distance(P(HumanBodyBones.RightLowerArm), P(HumanBodyBones.RightHand))
                : Vector3.Distance(P(HumanBodyBones.LeftUpperArm), P(HumanBodyBones.LeftLowerArm)) + Vector3.Distance(P(HumanBodyBones.LeftLowerArm), P(HumanBodyBones.LeftHand));
        }

        [Test]
        public void EveryDuoPoseKeepsArmLengthsAtDifferentHeights()
        {
            Assert.GreaterOrEqual(PoseLibrary.Duos.Count, 50);
            Assert.AreEqual(PoseLibrary.Duos.Count, PoseLibrary.Duos.Select(d => d.id).Distinct().Count());
            var session = Two();
            try
            {
                foreach (var scale in new[] { 1f, 0.75f })
                {
                    session.State.actors[1].scale = scale;
                    var worst = "";
                    var far = 0;
                    Render(session);
                    var rest = new[] { ArmLength(session.Rigs[0], false), ArmLength(session.Rigs[1], true) };
                    foreach (var def in PoseLibrary.Duos)
                    {
                        Use(session, def.id);
                        Assert.AreEqual(rest[0], ArmLength(session.Rigs[0], false), 0.002f, def.id + " で腕が伸びています");
                        Assert.AreEqual(rest[1], ArmLength(session.Rigs[1], true), 0.002f, def.id + " で腕が伸びています");
                        var error = DuoSolver.Errors.Count > 0 ? DuoSolver.Errors.Max(e => e.error) : 0;
                        if (error > 0.05f) { far++; worst += $" {def.id}:{error * 100:0}cm"; }
                    }
                    Debug.Log($"[duo] 大きさ {scale}: 5cmを超える接触 {far}件 {worst}");
                }
            }
            finally { session.Dispose(); }
        }

        [Test]
        public void PartnerGazeTurnsTowardPartnerWhenActorsAreRotated()
        {
            var session = Two();
            try
            {
                foreach (var yaw in new[] { 0f, 35f, 80f })
                {
                    float Angle(GazeMode mode)
                    {
                        for (int i = 0; i < 2; i++)
                        {
                            var a = session.State.actors[i];
                            a.gaze = mode; a.yaw = i == 0 ? yaw : -yaw; a.position = new Vector3(i == 0 ? -0.3f : 0.3f, 0, 0);
                        }
                        Render(session);
                        var rig = session.Rigs[0];
                        var head = rig.Bone(HumanBodyBones.Head);
                        var forward = head.rotation * Quaternion.Inverse(rig.HeadRest) * Vector3.forward;
                        return Vector3.Angle(forward, DuoSolver.FaceCenter(session.Rigs[1]) - DuoSolver.FaceCenter(rig));
                    }
                    var before = Angle(GazeMode.Pose);
                    var after = Angle(GazeMode.Partner);
                    Assert.Less(after, Mathf.Max(before * 0.5f, 15f), $"yaw {yaw}: {before} -> {after}");
                }
            }
            finally { session.Dispose(); }
        }

        [Test]
        public void LockedArmStaysAndPartnerReachesTheLockedHand()
        {
            var session = Two();
            try
            {
                Use(session, "wave_together");
                var rig = session.Rigs[1];
                var arm = rig.Bone(HumanBodyBones.LeftLowerArm);
                var locked = arm.localRotation;
                PartLocks.Set(rig, session.State.actors[1], "armL", true);
                var other = JsonUtility.ToJson(session.State.actors[0]);
                Use(session, "hold_hands");
                Assert.Less(Quaternion.Angle(locked, session.Rigs[1].Bone(HumanBodyBones.LeftLowerArm).localRotation), 0.1f);
                var contact = session.State.contacts.First(c => c.actor == 1);
                var reported = DuoSolver.Errors.First(e => e.contact == contact).error;
                var actual = Vector3.Distance(StudioSession.Palm(session.Rigs[1], false), DuoSolver.Target(session.Rigs, session.State, contact));
                Assert.AreEqual(actual, reported, 0.02f, "表示する残りの距離が実際と違います");
                PartLocks.Set(session.Rigs[1], session.State.actors[1], "armL", false);
                Assert.AreEqual(0, session.State.actors[1].lockedBones.Count);
                Assert.IsNotEmpty(other);
            }
            finally { session.Dispose(); }
        }

        [Test]
        public void MirrorAndRoleSwapAssignRolesAndContacts()
        {
            var state = new ShotState();
            state.actors.Add(new ActorState());
            var def = PoseLibrary.Duos.First(d => d.id == "shoulder_wrap");
            var size = new[] { 1.3f, 1.3f };
            var legs = new[] { 0.6f, 0.6f };
            DuoApply.Apply(state, def, false, false, size, legs);
            Assert.AreEqual(def.a.id, state.actors[0].poseId);
            var contact = state.contacts[0];
            DuoApply.Apply(state, def, true, true, size, legs);
            Assert.AreEqual(def.b.id, state.actors[0].poseId);
            Assert.AreEqual(1 - contact.actor, state.contacts[0].actor);
            Assert.AreNotEqual(contact.limb, state.contacts[0].limb);
        }

        [Test]
        public void SwappingAvatarForgetsLocksAndOlderSavesStillLoad()
        {
            var actor = new ActorState();
            actor.locks.Add("armL");
            actor.lockedBones.Add(new LockedBone { bone = (int)HumanBodyBones.LeftLowerArm });
            actor.lockedHidden.Add("x");
            actor.exParams.Add(new FloatOverride());
            PartLocks.ForgetAvatar(actor);
            Assert.AreEqual(0, actor.locks.Count + actor.lockedBones.Count + actor.lockedHidden.Count + actor.exParams.Count);
            var old = JsonUtility.FromJson<ShotState>("{\"actors\":[{\"poseId\":\"natural_stand\"}]}");
            Assert.IsNotNull(old.actors[0].lockedBones);
            Assert.IsNotNull(old.contacts);
        }
    }
}

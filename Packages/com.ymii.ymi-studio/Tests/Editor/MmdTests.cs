using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using Ymi.PhotoStudio.Mmd;

namespace Ymi.PhotoStudio.Tests
{
    public class MmdTests
    {
        GameObject source;
        UnityEngine.SceneManagement.Scene stageScene;

        sealed class Holder { public AvatarRig rig; }

        static VmdMotion Motion(params (string bone, int frame, Vector3 position, Quaternion rotation)[] keys)
        {
            var m = new VmdMotion();
            foreach (var k in keys)
            {
                if (!m.bones.TryGetValue(k.bone, out var list)) m.bones[k.bone] = list = new System.Collections.Generic.List<BoneKey>();
                list.Add(new BoneKey { frame = k.frame, position = k.position, rotation = k.rotation });
                m.lastFrame = Mathf.Max(m.lastFrame, k.frame);
            }
            return m;
        }

        static string Write(VmdMotion m, string name)
        {
            var path = Path.Combine(Path.GetTempPath(), "ymi_test_" + name + ".vmd");
            File.WriteAllBytes(path, VmdWriter.Write(m));
            MmdLibrary.Clear();
            return path;
        }

        static void WithRig(System.Action<StudioSession, AvatarRig> body, System.Action<ActorState> setup)
        {
            var go = Mannequin.Create("TestMannequin");
            try
            {
                using (var session = new StudioSession())
                {
                    session.SetActor(0, go);
                    setup(session.State.actors[0]);
                    session.State.actors[0].position = Vector3.zero;
                    session.Solve();
                    body(session, session.Rigs[0]);
                }
            }
            finally { Object.DestroyImmediate(go); }
        }

        static void Mmd(ActorState a, string path, double seconds, System.Action<MmdSettings> options = null)
        {
            a.poseId = MmdPlayer.PoseId; a.clipPath = path; a.clipTime = (float)seconds;
            a.mmd = new MmdSettings { armAvoid = false, limitJoints = false };
            options?.Invoke(a.mmd);
        }

        static Vector3 P(AvatarRig r, HumanBodyBones b) => r.Bone(b).position;
        static Vector3 Dir(AvatarRig r, HumanBodyBones a, HumanBodyBones b) => (P(r, b) - P(r, a)).normalized;

        [Test]
        public void VmdRoundTripKeepsNamesAndValues()
        {
            var m = MmdSample.Motion();
            var read = VmdReader.Read(VmdWriter.Write(m));
            Assert.AreEqual("motion", read.Kind);
            Assert.AreEqual(240, read.lastFrame);
            Assert.IsTrue(read.bones.ContainsKey("左足IK"), "全角半角をそろえる");
            Assert.AreEqual(m.bones["左腕"].Count, read.bones["左腕"].Count);
            Assert.AreEqual(1f, read.morphs["まばたき"].Max(k => k.weight), 1e-5f);
            var camera = VmdReader.Read(VmdWriter.Write(MmdSample.Camera()));
            Assert.AreEqual("camera", camera.Kind);
            Assert.AreEqual(4, camera.cameras.Count);
        }

        [Test]
        public void KindIsDecidedByContent()
        {
            var lip = new VmdMotion();
            lip.morphs["あ"] = new System.Collections.Generic.List<MorphKey> { new MorphKey { weight = 1 } };
            Assert.AreEqual("lip", VmdReader.Read(VmdWriter.Write(lip)).Kind);
            lip.morphs["まばたき"] = new System.Collections.Generic.List<MorphKey> { new MorphKey() };
            Assert.AreEqual("face", VmdReader.Read(VmdWriter.Write(lip)).Kind);
        }

        [Test]
        public void BrokenFilesAreRejected()
        {
            Assert.Throws<InvalidDataException>(() => VmdReader.Read(Encoding.ASCII.GetBytes("not a vmd file at all, really not one........")));
            var good = VmdWriter.Write(MmdSample.Motion());
            Assert.Throws<InvalidDataException>(() => VmdReader.Read(good.Take(70).ToArray()));
            var huge = (byte[])good.Clone();
            huge[50] = huge[51] = huge[52] = 0xFF; huge[53] = 0x7F;   // ボーン件数を異常値に
            Assert.Throws<InvalidDataException>(() => VmdReader.Read(huge));
            Assert.Throws<InvalidDataException>(() => MmdModel.Read(Encoding.ASCII.GetBytes("PMX \0\0\0\0garbage")));
        }

        [Test]
        public void BezierMatchesLinearAndEases()
        {
            Assert.AreEqual(0.3f, MmdCurve.Bezier(0.2f, 0.2f, 0.8f, 0.8f, 0.3f), 1e-4f);
            Assert.Less(MmdCurve.Bezier(0.9f, 0f, 1f, 0.1f, 0.5f), 0.2f);
            var keys = new System.Collections.Generic.List<BoneKey>
            {
                new BoneKey { frame = 0, rotation = Quaternion.identity },
                new BoneKey { frame = 10, position = new Vector3(10, 0, 0), rotation = Quaternion.identity, curve = VmdWriter.BoneCurve(127, 0, 127, 0) },
            };
            Assert.Less(MmdCurve.Bone(keys, 5).position.x, 3f, "後ろのキーの曲線を使う");
            Assert.AreEqual(10, MmdCurve.Bone(keys, 10).position.x, 1e-4f);
        }

        [Test]
        public void CameraCutIsNotInterpolated()
        {
            var keys = MmdSample.Camera().cameras;
            Assert.AreEqual(-38, MmdCurve.Camera(keys, 119.5f).distance, 1e-3f);
            Assert.AreEqual(-22, MmdCurve.Camera(keys, 120).distance, 1e-3f);
        }

        [Test]
        public void CameraLooksAtTheFront()
        {
            var m = new VmdMotion();
            m.cameras.Add(new CameraKey { distance = -45, target = new Vector3(0, 10, 0), fov = 30 });
            var view = MmdCamera.Evaluate(m, new MmdCameraSettings { scale = 0.08f }, 0, 0, 16f / 9).Value;
            Assert.AreEqual(3.6f, view.position.z, 0.01f, "アバターの正面(+Z)に置く");
            Assert.AreEqual(0.8f, view.position.y, 0.01f);
            Assert.Less(Vector3.Angle(Quaternion.Euler(view.euler) * Vector3.forward, Vector3.back), 1f);
        }

        [Test]
        public void RestMotionGivesTPoseSourceAPose()
        {
            var path = Write(Motion(("センター", 0, Vector3.zero, Quaternion.identity)), "rest");
            WithRig((s, rig) =>
            {
                var arm = Dir(rig, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm);
                Assert.Less(arm.x, -0.6f, "左腕はアバターの左(-X)");
                Assert.Less(arm.y, -0.45f, "元モデルのAポーズ(約37度)になる");
                Assert.AreEqual(0.07f, P(rig, HumanBodyBones.LeftFoot).y, 0.01f);
                Assert.AreEqual(0.75f, P(rig, HumanBodyBones.Hips).y, 0.02f);
            }, a => Mmd(a, path, 0));
        }

        [Test]
        public void LeftArmRaiseStaysLeft()
        {
            // MMDの左腕は +X。+Z回転で上がる
            var path = Write(Motion(("左腕", 0, Vector3.zero, Quaternion.Euler(0, 0, 90))), "arm");
            WithRig((s, rig) =>
            {
                Assert.Greater(Dir(rig, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm).y, 0.7f);
                Assert.Less(Dir(rig, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm).y, -0.45f);
            }, a => Mmd(a, path, 0));
        }

        [Test]
        public void CenterDownBendsKneesAndKeepsFeet()
        {
            var path = Write(Motion(("センター", 0, new Vector3(0, -3, 0), Quaternion.identity), ("左足IK", 0, Vector3.zero, Quaternion.identity),
                ("右足IK", 0, Vector3.zero, Quaternion.identity)), "squat");
            WithRig((s, rig) =>
            {
                Assert.Less(P(rig, HumanBodyBones.Hips).y, 0.6f);
                foreach (var (foot, knee, x) in new[] { (HumanBodyBones.LeftFoot, HumanBodyBones.LeftLowerLeg, -0.07f), (HumanBodyBones.RightFoot, HumanBodyBones.RightLowerLeg, 0.07f) })
                {
                    Assert.Less(Vector3.Distance(P(rig, foot), new Vector3(x, 0.07f, -0.008f)), 0.015f, "足は床の元の位置");
                    Assert.Greater(P(rig, knee).z, 0.05f, "膝は前に曲がる");
                }
            }, a => Mmd(a, path, 0));
        }

        [Test]
        public void LowerBodyRotationDoesNotTurnUpperBody()
        {
            var path = Write(Motion(("下半身", 0, Vector3.zero, Quaternion.Euler(0, 40, 0))), "hips");
            WithRig((s, rig) =>
            {
                var hips = Dir(rig, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg);
                var shoulders = Dir(rig, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm);
                Assert.Greater(Mathf.Abs(hips.z), 0.5f);
                Assert.Less(Mathf.Abs(shoulders.z), 0.05f);
            }, a => Mmd(a, path, 0, o => o.ikMode = 2));
        }

        [Test]
        public void MirrorSwapsSides()
        {
            var path = Write(Motion(("左腕", 0, Vector3.zero, Quaternion.Euler(0, 0, 90))), "mirror");
            WithRig((s, rig) =>
            {
                Assert.Greater(Dir(rig, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm).y, 0.7f);
                Assert.Less(Dir(rig, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm).y, -0.45f);
            }, a => { Mmd(a, path, 0); a.mirror = true; });
        }

        [Test]
        public void EvaluationDoesNotDependOnOrder()
        {
            var path = Write(MmdSample.Motion(), "order");
            var go = Mannequin.Create("TestMannequin");
            try
            {
                using (var session = new StudioSession())
                {
                    session.SetActor(0, go);
                    var times = new[] { 0.0, 1.3, 2.55, 4.0, 7.9 };
                    Vector3[] Sample(double t)
                    {
                        Mmd(session.State.actors[0], path, t, o => o.armAvoid = true);
                        session.Solve();
                        return new[] { HumanBodyBones.LeftHand, HumanBodyBones.RightFoot, HumanBodyBones.Head }.Select(b => P(session.Rigs[0], b)).ToArray();
                    }
                    var forward = times.Select(Sample).ToArray();
                    var backward = times.Reverse().Select(Sample).Reverse().ToArray();
                    for (int i = 0; i < times.Length; i++)
                        for (int k = 0; k < 3; k++) Assert.Less(Vector3.Distance(forward[i][k], backward[i][k]), 1e-4f, $"t={times[i]} bone={k}");
                }
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void MorphsDriveBlendShapes()
        {
            var path = Write(MmdSample.Motion(), "morph");
            WithRig((s, rig) =>
            {
                var face = rig.Face;
                Assert.Greater(face.GetBlendShapeWeight(face.sharedMesh.GetBlendShapeIndex("まばたき")), 95f);
                Assert.Less(face.GetBlendShapeWeight(face.sharedMesh.GetBlendShapeIndex("mouth_smile")), 1f, "選んでいる表情は重ねない");
            }, a => Mmd(a, path, 4 / 30.0));
        }

        [Test]
        public void VpdIsReadAsSingleFrame()
        {
            const string text = "Vocaloid Pose Data file\r\n\r\nmodel.osm;\t\t// parent\r\n1;\t\t// count\r\n\r\nBone0{左腕\r\n  0.0,0.0,0.0;\t// trans\r\n  0.000000,0.000000,0.707107,0.707107;\t// quat\r\n}\r\n";
            var m = VpdReader.Parse(text);
            Assert.AreEqual(1, m.bones.Count);
            Assert.AreEqual(90, m.bones["左腕"][0].rotation.eulerAngles.z, 0.1f);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio.Tests
{
    public class LibraryTests
    {
        static void Unique(IEnumerable<string> ids) => CollectionAssert.AllItemsAreUnique(ids.ToList());

        [Test]
        public void PresetCountsMeetTargets()
        {
            Assert.GreaterOrEqual(PoseLibrary.All.Count, 60);
            Assert.GreaterOrEqual(ExpressionLibrary.All.Count, 30);
            Assert.GreaterOrEqual(BackgroundLibrary.All.Count, 20);
            Assert.GreaterOrEqual(LightingLibrary.All.Count, 18);
            Assert.GreaterOrEqual(FilterLibrary.All.Count, 15);
            Assert.GreaterOrEqual(ShotPresets.All.Count, 30);
        }

        [Test]
        public void IdsAreUnique()
        {
            Unique(PoseLibrary.All.Select(x => x.id));
            Unique(ExpressionLibrary.All.Select(x => x.id));
            Unique(BackgroundLibrary.All.Select(x => x.id));
            Unique(LightingLibrary.All.Select(x => x.id));
            Unique(FilterLibrary.All.Select(x => x.id));
            Unique(PropLibrary.All.Select(x => x.id));
            Unique(ShotPresets.All.Select(x => x.id));
        }

        [Test]
        public void ShootPresetsReferenceExistingItems()
        {
            foreach (var p in ShotPresets.All)
            {
                Assert.AreEqual(p.pose, PoseLibrary.Get(p.pose).id, p.id);
                Assert.AreEqual(p.expression, ExpressionLibrary.Get(p.expression).id, p.id);
                Assert.AreEqual(p.background, BackgroundLibrary.Get(p.background).id, p.id);
                Assert.AreEqual(p.lighting, LightingLibrary.Get(p.lighting).id, p.id);
                Assert.AreEqual(p.filter, FilterLibrary.Get(p.filter).id, p.id);
                Assert.AreEqual(p.framing, Framing.Get(p.framing).id, p.id);
            }
        }

        [Test]
        public void ShotStateSurvivesJson()
        {
            var state = new ShotState();
            ShotPresets.All[1].Apply(state);
            state.actors[0].boneOffsets.Add(new BoneOffset { bone = 3, euler = new Vector3(1, 2, 3) });
            Assert.AreEqual(JsonUtility.ToJson(state), JsonUtility.ToJson(state.Clone()));
        }

        [Test]
        public void AutoShootKeepsLockedParts()
        {
            var current = new ShotState();
            current.background.id = "cafe";
            current.actors[0].poseId = "walk";
            var list = AutoShoot.Generate(current, "かわいい", new[] { "background", "pose" }, 8, 3);
            Assert.AreEqual(8, list.Count);
            Assert.IsTrue(list.All(s => s.background.id == "cafe" && s.actors[0].poseId == "walk"));
        }

        [Test]
        public void UserPresetWriteReadRenameDelete()
        {
            var name = "test-" + Guid.NewGuid().ToString("N");
            var preset = new UserPreset { name = name, kind = PresetKind.Camera, state = new ShotState() };
            preset.state.camera.yaw = 12;
            UserStore.Write(preset);
            try
            {
                var target = new ShotState();
                UserStore.Read(preset.path).ApplyTo(target);
                Assert.AreEqual(12, target.camera.yaw);
                UserStore.Rename(preset, name + "-renamed");
                Assert.IsTrue(File.Exists(preset.path));
                StringAssert.Contains("renamed", preset.path);
            }
            finally { UserStore.Delete(preset); }
            Assert.IsFalse(File.Exists(preset.path));
        }

        [Test]
        public void NextPathNeverOverwrites()
        {
            var folder = Path.Combine(Path.GetTempPath(), "yps-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var settings = new ExportSettings { folder = folder, template = "a:b_{avatar}" };
                var first = PhotoExport.NextPath(settings, "x/y", "p", new DateTime(2026, 1, 1));
                File.WriteAllText(first, "");
                var second = PhotoExport.NextPath(settings, "x/y", "p", new DateTime(2026, 1, 1));
                Assert.AreNotEqual(first, second);
                Assert.AreEqual(folder, Path.GetDirectoryName(second));
            }
            finally { Directory.Delete(folder, true); }
        }
    }

    /// <summary>プロジェクト内のHumanoid Prefabを使う。見つからなければスキップする。</summary>
    public class SessionTests
    {
        static GameObject FindAvatar() =>
            AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p == System.Environment.GetEnvironmentVariable("YMI_TEST_AVATAR") ? 0 : 1).ThenBy(p => p)
                .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .FirstOrDefault(g => g != null && AvatarRig.Validate(g) == null && g.GetComponentInChildren<SkinnedMeshRenderer>() != null);

        static string Snapshot(GameObject go) => string.Join(";", go.GetComponentsInChildren<Transform>(true)
            .Select(t => $"{t.name},{t.localPosition},{t.localRotation},{t.localScale},{t.gameObject.activeSelf},{t.gameObject.tag}")) +
            string.Join(";", go.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r =>
                r.enabled + ":" + string.Join(",", Enumerable.Range(0, r.sharedMesh != null ? r.sharedMesh.blendShapeCount : 0).Select(r.GetBlendShapeWeight)))) +
            go.GetComponentsInChildren<Component>(true).Length;

        [Test]
        public void CaptureDoesNotTouchSourceAndReleasesStage()
        {
            var avatar = FindAvatar();
            if (avatar == null) Assert.Ignore("Humanoid prefab not found");
            var before = Snapshot(avatar);
            var path = AssetDatabase.GetAssetPath(avatar);
            var bytes = File.ReadAllBytes(path);
            var stages = Stage.LiveCount;
            var session = new StudioSession();
            try
            {
                session.SetActor(0, avatar);
                ShotPresets.All[0].Apply(session.State);
                var photo = session.Capture(256, 320);
                Assert.Greater(photo.GetPixels32().Select(c => c.r).Distinct().Count(), 20, "画像がほぼ単色です");
                UnityEngine.Object.DestroyImmediate(photo);
            }
            finally { session.Dispose(); }
            Assert.AreEqual(stages, Stage.LiveCount);
            Assert.AreEqual(before, Snapshot(avatar));
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(path));
        }

        [Test]
        public void TransparentCaptureHasAlphaAndNoFringe()
        {
            var avatar = FindAvatar();
            if (avatar == null) Assert.Ignore("Humanoid prefab not found");
            var session = new StudioSession();
            try
            {
                session.SetActor(0, avatar);
                Framing.ApplyPreset(session.State.camera, "full");
                var photo = session.Capture(512, 640, CaptureMode.Transparent);
                var pixels = photo.GetPixels32();
                Assert.AreEqual(0, pixels[0].a, "角が透明ではありません");
                Assert.AreEqual(0, pixels[pixels.Length - 1].a);
                Assert.Greater(pixels.Count(c => c.a == 255), pixels.Length / 40, "不透明な画素が少なすぎます");
                Assert.Greater(pixels.Count(c => c.a > 0 && c.a < 255), 50, "縁の半透明がありません");
                UnityEngine.Object.DestroyImmediate(photo);
            }
            finally { session.Dispose(); }
        }

        [Test]
        public void CaptureRestoresEditorSettings()
        {
            var avatar = FindAvatar();
            if (avatar == null) Assert.Ignore("Humanoid prefab not found");
            var shadow = QualitySettings.shadowDistance;
            var async = ShaderUtil.allowAsyncCompilation;
            var fog = RenderSettings.fog;
            var ambient = RenderSettings.ambientMode;
            var session = new StudioSession();
            try
            {
                session.SetActor(0, avatar);
                UnityEngine.Object.DestroyImmediate(session.Capture(128, 128));
            }
            finally { session.Dispose(); }
            Assert.AreEqual(shadow, QualitySettings.shadowDistance);
            Assert.AreEqual(async, ShaderUtil.allowAsyncCompilation);
            Assert.AreEqual(fog, RenderSettings.fog);
            Assert.AreEqual(ambient, RenderSettings.ambientMode);
        }
    }
}

namespace Ymi.PhotoStudio.Tests
{
    /// <summary>レビューで見つかった不具合の回帰テスト。</summary>
    public class RegressionTests
    {
        static GameObject FindAvatar()
        {
            var avatar = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p == System.Environment.GetEnvironmentVariable("YMI_TEST_AVATAR") ? 0 : 1).ThenBy(p => p)
                .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .FirstOrDefault(g => g != null && AvatarRig.Validate(g) == null && g.GetComponentInChildren<SkinnedMeshRenderer>() != null);
            if (avatar == null) Assert.Ignore("Humanoid prefab not found");
            return avatar;
        }

        static Color32[] Pixels(StudioSession s, CaptureMode mode)
        {
            s.MarkDirty();
            var tex = s.Capture(256, 320, mode);
            var px = tex.GetPixels32();
            UnityEngine.Object.DestroyImmediate(tex);
            return px;
        }

        [Test]
        public void FaceReferenceOutsideAvatarIsNeverWritten()
        {
            var prefab = FindAvatar();
            // 開いているシーンを変更しないよう、Preview Sceneに置く
            var scene = new Stage();
            var a = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene.Scene);
            var b = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene.Scene);
            var session = new StudioSession();
            try
            {
                var descriptor = a.GetComponents<MonoBehaviour>().FirstOrDefault(m => m != null && m.GetType().Name == "VRCAvatarDescriptor");
                if (descriptor == null) Assert.Ignore("VRCAvatarDescriptor not found");
                var field = descriptor.GetType().GetField("VisemeSkinnedMesh");
                var other = b.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .OrderByDescending(r => r.sharedMesh != null ? r.sharedMesh.blendShapeCount : 0).First();
                field.SetValue(descriptor, other);
                Func<string> weights = () => string.Join(",", Enumerable.Range(0, other.sharedMesh.blendShapeCount).Select(other.GetBlendShapeWeight));
                var before = weights();
                session.SetActor(0, a);
                session.State.actors[0].expressionId = "big_smile";
                session.Apply(1);
                Assert.AreEqual(before, weights());
            }
            finally
            {
                session.Dispose();
                scene.Dispose();
            }
        }

        [Test]
        public void TwoAvatarsWithOneActorStateStillRender()
        {
            var avatar = FindAvatar();
            var session = new StudioSession();
            try
            {
                session.SetActor(0, avatar);
                session.SetActor(1, avatar);
                session.State = new ShotState();
                Assert.DoesNotThrow(() => Pixels(session, CaptureMode.Full));
                Assert.AreEqual(2, session.State.actors.Count);
                Assert.AreNotEqual(session.State.actors[0].position, session.State.actors[1].position);
            }
            finally { session.Dispose(); }
        }

        [Test]
        public void PropModesAndFollowing()
        {
            var session = new StudioSession();
            try
            {
                session.SetActor(0, FindAvatar());
                Framing.ApplyPreset(session.State.camera, "full");
                var without = Pixels(session, CaptureMode.Transparent).Count(c => c.a > 8);
                session.State.actors[0].props.Add(new PropState { id = "chair", position = new Vector3(0.6f, 0, 0) });
                session.State.camera.zoom = 0.7f;
                var withProp = Pixels(session, CaptureMode.Transparent);
                var avatarOnly = Pixels(session, CaptureMode.AvatarOnly);
                Assert.Greater(withProp.Count(c => c.a > 8), avatarOnly.Count(c => c.a > 8), "アバターのみに小物が残っています");

                var shadow = Pixels(session, CaptureMode.ShadowOnly);
                Assert.IsTrue(shadow.Where(c => c.a > 8).All(c => c.r < 90 && c.g < 90 && c.b < 90), "影のみに物体が写っています");

                session.State.actors[0].props[0] = new PropState { id = "mug", attach = (int)HumanBodyBones.RightHand };
                session.MarkDirty();
                session.Apply(0.8f);
                var mug = FindInStage(session, "mug");
                var before = mug.position;
                session.State.actors[0].handRightOffset = new Vector3(0, 0.2f, 0);
                session.MarkDirty();
                session.Apply(0.8f);
                Assert.Greater(FindInStage(session, "mug").position.y - before.y, 0.05f, "小物が手に追従していません");
                Assert.IsTrue(without > 0);
            }
            finally { session.Dispose(); }
        }

        [Test]
        public void CloseFramingWithTwoAvatarsStaysClose()
        {
            var avatar = FindAvatar();
            var session = new StudioSession();
            try
            {
                session.SetActor(0, avatar);
                session.SetActor(1, avatar);
                Framing.ApplyPreset(session.State.camera, "full");
                session.MarkDirty();
                session.Apply(0.8f);
                var full = Vector3.Distance(session.Camera.transform.position, session.CameraTarget);
                Framing.ApplyPreset(session.State.camera, "bust");
                session.MarkDirty();
                session.Apply(0.8f);
                Assert.Less(Vector3.Distance(session.Camera.transform.position, session.CameraTarget), full * 0.8f);
                foreach (var rig in session.Rigs)
                {
                    var head = session.Camera.WorldToViewportPoint(rig.Bone(HumanBodyBones.Head).position);
                    Assert.IsTrue(head.x > 0 && head.x < 1 && head.y > 0 && head.y < 1, "頭が画面外です");
                }
            }
            finally { session.Dispose(); }
        }

        [Test]
        public void UmbrellaStaysInFrameFromAnyAngle()
        {
            var session = new StudioSession();
            try
            {
                session.SetActor(0, FindAvatar());
                ShotPresets.SetPose(session.State.actors[0], "hold_umbrella");
                Framing.ApplyPreset(session.State.camera, "full");
                foreach (var yaw in new[] { -45f, 0f, 18f, 45f })
                {
                    session.State.camera.yaw = yaw;
                    session.MarkDirty();
                    session.Apply(9f / 16f);
                    foreach (var r in FindInStage(session, "umbrella").GetComponentsInChildren<MeshRenderer>())
                        foreach (var corner in new[] { r.bounds.min, r.bounds.max, new Vector3(r.bounds.min.x, r.bounds.max.y, r.bounds.max.z), new Vector3(r.bounds.max.x, r.bounds.max.y, r.bounds.min.z) })
                        {
                            var v = session.Camera.WorldToViewportPoint(corner);
                            Assert.IsTrue(v.x >= 0 && v.x <= 1 && v.y >= 0 && v.y <= 1, "yaw " + yaw + " で傘が切れます: " + v);
                        }
                }
            }
            finally { session.Dispose(); }
        }

        static Transform FindInStage(StudioSession session, string name) =>
            session.Camera.scene.GetRootGameObjects().Where(g => g.name == "props")
                .SelectMany(g => g.GetComponentsInChildren<Transform>()).First(t => t.name == name);

        [Test]
        public void UserPresetAppliesToSelectedActor()
        {
            var preset = new UserPreset { kind = PresetKind.Expression, state = new ShotState() };
            preset.state.actors[0].expressionId = "wink_l";
            var target = new ShotState();
            StudioSession.NormalizeActors(target, 2);
            preset.ApplyTo(target, 1);
            Assert.AreEqual("smile", target.actors[0].expressionId);
            Assert.AreEqual("wink_l", target.actors[1].expressionId);
        }
    }
}

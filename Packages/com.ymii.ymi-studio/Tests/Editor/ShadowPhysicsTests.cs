using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio.Tests
{
    /// <summary>影・質感・揺れ物のテスト。PhysBoneとlilToonを持つアバターが無ければスキップする。</summary>
    public class ShadowPhysicsTests
    {
        static GameObject FindAvatar()
        {
            var avatar = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p == System.Environment.GetEnvironmentVariable("YMI_TEST_AVATAR") ? 0 : 1).ThenBy(p => p)
                .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .FirstOrDefault(g => g != null && AvatarRig.Validate(g) == null &&
                    g.GetComponentsInChildren<MonoBehaviour>(true).Any(m => m != null && m.GetType().Name == "VRCPhysBone"));
            if (avatar == null) Assert.Ignore("PhysBone avatar not found");
            return avatar;
        }

        static string Materials(GameObject go) => string.Join(";", go.GetComponentsInChildren<Renderer>(true)
            .SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().Select(m => EditorJsonUtility.ToJson(m) + EditorUtility.IsDirty(m)));

        static string Bones(StudioSession s) => string.Join(";", s.Rigs[0].Physics.SelectMany(c => c.bones).Where(b => b != null)
            .Select(b => { var q = b.localRotation; return $"{q.x:F5},{q.y:F5},{q.z:F5},{q.w:F5}"; }));

        static Color32[] Pixels(StudioSession s, CaptureMode mode = CaptureMode.Full)
        {
            s.MarkDirty();
            var t = s.Capture(256, 256, mode);
            try { return t.GetPixels32(); }
            finally { Object.DestroyImmediate(t); }
        }

        static int Changed(Color32[] a, Color32[] b) => a.Where((c, i) => Mathf.Abs(c.r - b[i].r) + Mathf.Abs(c.g - b[i].g) + Mathf.Abs(c.b - b[i].b) + Mathf.Abs(c.a - b[i].a) > 12).Count();

        static void Everything(StudioSession s)
        {
            var st = s.State;
            st.post.dof = 0;
            foreach (var p in s.Parts(0))
                st.actors[0].parts.Add(new PartLook
                {
                    part = p.id, receive = 1, castOff = p.auto == PartCategory.FrontHair,
                    edits = new List<PropEdit> { new PropEdit { name = "_ShadowStrength", value = 1 } },
                });
            st.shadow.rules.Add(new ShadowRule { receivers = PartNames.FaceGroup, casters = PartNames.Hair });
            st.shadow.avatarNoReceive = false;
            st.shadow.ao = 0.5f; st.shadow.contact = 0.5f; st.shadow.cascades = 2; st.shadow.backgroundNoCast = true;
            st.face.brightness = 0.3f; st.face.bangs = 1;
            st.actors[0].physics.enabled = true;
            st.actors[0].physics.colliders = PhotoColliders.Generate(s.Rigs[0]);
            Wind.Preset(4, st.wind, out _, out _);
        }

        [Test]
        public void OldJsonLoadsWithEverythingOff()
        {
            var state = JsonUtility.FromJson<ShotState>("{\"version\":1,\"actors\":[{\"poseId\":\"natural_stand\"}]}");
            Assert.IsFalse(state.actors[0].physics.enabled);
            Assert.AreEqual(0, state.actors[0].parts.Count);
            Assert.AreEqual(1f, state.shadow.strength);
            Assert.AreEqual(0, state.shadow.rules.Count);
            Assert.AreEqual(0f, state.face.brightness);
        }

        [Test]
        public void NewStateSurvivesJson()
        {
            var state = new ShotState();
            state.face.eyes = 0.4f;
            state.shadow.rules.Add(new ShadowRule { receivers = 1, casters = 16 });
            var chain = new ChainSet { id = "a/b", mode = 2 };
            chain.pose.Add(new BonePose { bone = "c", rotation = Quaternion.Euler(10, 20, 30) });
            chain.curves.Add(new CurveOverride { name = "pullCurve", curve = AnimationCurve.Linear(0, 1, 1, 0.2f) });
            state.actors[0].physics.chains.Add(chain);
            var copy = state.Clone();
            Assert.AreEqual(0.4f, copy.face.eyes);
            Assert.AreEqual(16, copy.shadow.rules[0].casters);
            Assert.AreEqual("c", copy.actors[0].physics.chains[0].pose[0].bone);
            Assert.AreEqual(0.6f, copy.actors[0].physics.chains[0].curves[0].curve.Evaluate(0.5f), 0.01f);
        }

        [Test]
        public void AllFeaturesLeaveSourceAndSettingsUntouched()
        {
            var avatar = FindAvatar();
            var materials = Materials(avatar);
            var bytes = File.ReadAllBytes(AssetDatabase.GetAssetPath(avatar));
            var distance = QualitySettings.shadowDistance;
            var cascades = QualitySettings.shadowCascades;
            var stages = Stage.LiveCount;
            using (var s = new StudioSession())
            {
                s.SetActor(0, avatar);
                s.Apply(1);
                Everything(s);
                var renderers = s.Rigs[0].Root.GetComponentsInChildren<Renderer>(true).Length;
                foreach (var mode in new[] { CaptureMode.Full, CaptureMode.Transparent, CaptureMode.AvatarOnly, CaptureMode.ShadowOnly, CaptureMode.BackgroundOnly })
                    Pixels(s, mode);
                Assert.AreEqual(renderers, s.Rigs[0].Root.GetComponentsInChildren<Renderer>(true).Length, "影の代理が残っています");
                s.State = new ShotState();
                Pixels(s);
                Assert.IsTrue(s.Parts(0).All(p => p.renderer.sharedMaterials[p.slot] == p.original), "元のMaterialへ戻っていません");
            }
            Assert.AreEqual(materials, Materials(avatar));
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(AssetDatabase.GetAssetPath(avatar)));
            Assert.AreEqual(distance, QualitySettings.shadowDistance);
            Assert.AreEqual(cascades, QualitySettings.shadowCascades);
            Assert.AreEqual(stages, Stage.LiveCount);
        }

        [Test]
        public void CompareShowsTheUneditedLook()
        {
            using (var s = new StudioSession())
            {
                s.SetActor(0, FindAvatar());
                s.State.post.dof = 0;
                Framing.ApplyPreset(s.State.camera, "face");
                var plain = Pixels(s);
                s.State.face.brightness = 0.8f;
                var lit = Pixels(s);
                Assert.Greater(Changed(plain, lit), 200, "顔の明るさが反映されていません");
                s.ShowOriginalLook = true;
                Assert.Less(Changed(plain, Pixels(s)), 30);
            }
        }

        [Test]
        public void SlotCastOffChangesShadowOnlyImage()
        {
            using (var s = new StudioSession())
            {
                s.SetActor(0, FindAvatar());
                s.State.post.dof = 0;
                Framing.ApplyPreset(s.State.camera, "full");
                s.State.camera.pitch = 30;
                var before = Pixels(s, CaptureMode.ShadowOnly);
                foreach (var p in s.Parts(0)) s.State.actors[0].parts.Add(new PartLook { part = p.id, castOff = p.auto != PartCategory.Body });
                var after = Pixels(s, CaptureMode.ShadowOnly);
                Assert.Greater(Changed(before, after), 20, "影が変わっていません");
            }
        }

        [Test]
        public void SimulationIsRepeatableAndIndependentOfCamera()
        {
            var avatar = FindAvatar();
            using (var s = new StudioSession())
            {
                s.SetActor(0, avatar);
                s.Apply(1);
                var rest = Bones(s);
                s.State.actors[0].physics.enabled = true;
                Wind.Preset(4, s.State.wind, out _, out _);
                s.MarkDirty(); s.Apply(1);
                var first = Bones(s);
                Assert.AreNotEqual(rest, first, "風と重力で形が変わりません");
                Assert.IsFalse(first.Contains("NaN"));
                s.State.actors[0].physics.frame = 30; s.MarkDirty(); s.Apply(1);
                Assert.AreNotEqual(first, Bones(s));
                s.State.actors[0].physics.frame = 120;
                s.State.camera.yaw = 70; s.State.camera.pitch = 20;
                s.MarkDirty(); s.Apply(2);
                Assert.AreEqual(first, Bones(s), "カメラや縦横比で揺れ物の形が変わりました");
            }
        }

        [Test]
        public void FrozenPoseSurvivesWindCameraAndReload()
        {
            var avatar = FindAvatar();
            string frozen, json;
            using (var s = new StudioSession())
            {
                s.SetActor(0, avatar);
                s.State.actors[0].physics.enabled = true;
                Wind.Preset(7, s.State.wind, out _, out _);
                s.Apply(1);
                foreach (var c in s.Rigs[0].Physics)
                    s.State.actors[0].physics.chains.Add(new ChainSet { id = c.id, mode = 2, pose = PhysSim.Snapshot(c) });
                frozen = Bones(s);
                s.State.wind.sources.Clear();
                s.State.actors[0].expressionId = "sad";
                s.State.camera.yaw = 45;
                s.MarkDirty(); s.Apply(1);
                Assert.AreEqual(frozen, Bones(s));
                json = JsonUtility.ToJson(s.State);
            }
            using (var s = new StudioSession())
            {
                s.SetActor(0, avatar);
                JsonUtility.FromJsonOverwrite(json, s.State);
                s.Apply(1);
                Assert.AreEqual(frozen, Bones(s), "保存した形が再現されません");
            }
        }

        /// <summary>水平に伸びた3本の合成チェーン。重力0.2なら根元は下向きまでの約2割で止まる。</summary>
        [Test]
        public void GravitySettlesInsteadOfCreepingDown()
        {
            var avatar = new GameObject("yps-test-avatar");
            try
            {
                var chain = new PhysChainData { id = "test", multiChild = 0, limitType = 0 };
                var parent = avatar.transform;
                for (int i = 0; i < 4; i++)
                {
                    var bone = new GameObject("b" + i).transform;
                    bone.SetParent(parent, false);
                    bone.localPosition = i == 0 ? Vector3.zero : Vector3.right * 0.1f;
                    chain.bones.Add(bone); chain.parents.Add(i - 1); chain.ratios.Add(i / 3f); chain.bindDirections.Add(Vector3.right);
                    parent = bone;
                }
                chain.root = chain.bones[0];
                chain.values["pull"] = 0.2f; chain.values["spring"] = 0.2f; chain.values["stiffness"] = 0; chain.values["gravity"] = 0.2f; chain.values["gravityFalloff"] = 0;
                float Angle(int frame)
                {
                    foreach (var b in chain.bones) b.localRotation = Quaternion.identity;
                    PhysSim.Apply(avatar.transform, new[] { chain }, new PhysicsState { enabled = true, frame = frame }, new WindState(), new PhysSim.Shape[0]);
                    return Vector3.Angle(Vector3.right, chain.bones[1].position - chain.bones[0].position);
                }
                var settled = Angle(300);
                Assert.AreEqual(18f, settled, 4f, "根元の角度");
                Assert.AreEqual(settled, Angle(600), 0.5f, "時間とともに下がり続けています");
                chain.values["gravity"] = 0;
                Assert.AreEqual(0f, Angle(300), 0.1f);
            }
            finally { Object.DestroyImmediate(avatar); }
        }

        [Test]
        public void FreezeThenUnfreezeKeepsTheShape()
        {
            using (var s = new StudioSession())
            {
                s.SetActor(0, FindAvatar());
                s.State.actors[0].physics.enabled = true;
                s.Apply(1);
                var before = Bones(s);
                foreach (var c in s.Rigs[0].Physics)
                    s.State.actors[0].physics.chains.Add(new ChainSet { id = c.id, mode = 0 });
                s.MarkDirty(); s.Apply(1);
                Assert.AreEqual(before, Bones(s), "設定の無い固定解除で胸などが動き出しました");
            }
        }

        static GameObject HairShadowAvatar()
        {
            var avatar = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p == System.Environment.GetEnvironmentVariable("YMI_TEST_AVATAR") ? 0 : 1).ThenBy(p => p)
                .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .FirstOrDefault(g => g != null && AvatarRig.Validate(g) == null && g.GetComponentsInChildren<Renderer>(true)
                    .Any(r => r.sharedMaterials.Any(m => m != null && m.name.Contains("HairShadow"))));
            if (avatar == null) Assert.Ignore("髪の影メッシュを持つアバターがありません");
            return avatar;
        }

        static StudioSession FaceSession()
        {
            var s = new StudioSession();
            s.SetActor(0, HairShadowAvatar());
            s.State.post.dof = 0;
            Framing.ApplyPreset(s.State.camera, "face");
            s.Apply(1);
            foreach (var p in s.Parts(0)) s.State.actors[0].parts.Add(new PartLook { part = p.id, receive = 1, edits = new List<PropEdit> { new PropEdit { name = "_ShadowStrength", value = 1 } } });
            return s;
        }

        [Test]
        public void OverlappingRulesDoNotCancelEachOther()
        {
            using (var s = FaceSession())
            {
                var eye = PartNames.Bit(PartCategory.Eye);
                s.State.shadow.rules.Add(new ShadowRule { receivers = PartNames.FaceGroup, casters = PartNames.Hair });
                s.State.shadow.rules.Add(new ShadowRule { receivers = eye, casters = PartNames.Bit(PartCategory.Clothes) });
                var two = Pixels(s);
                s.State.shadow.rules.Add(new ShadowRule { receivers = eye, casters = PartNames.Hair });
                Assert.Less(Changed(two, Pixels(s)), 20);
            }
        }

        [Test]
        public void BangsReliefIsProportional()
        {
            // アバターごとの前髪の影は照明次第で顔にほとんど出ないので、見える影用メッシュを自分で置く
            var go = Object.Instantiate(FindAvatar());
            var material = new Material(Shader.Find("Sprites/Default")) { name = "TestHairShadow", color = new Color(0.8f, 0, 0, 1) };
            try
            {
                var head = go.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(quad.GetComponent<Collider>());
                quad.name = "TestHairShadow";
                quad.transform.SetPositionAndRotation(head.position + new Vector3(0, 0.07f, 0.2f), Quaternion.Euler(0, 180, 0));
                quad.transform.localScale = Vector3.one * 0.08f;
                quad.transform.SetParent(head, true);
                quad.GetComponent<Renderer>().sharedMaterial = material;
                using (var s = new StudioSession())
                {
                    s.SetActor(0, go);
                    s.State.post.dof = 0;
                    Framing.ApplyPreset(s.State.camera, "face");
                    s.Apply(1);
                    Assert.IsTrue(s.Parts(0).Any(p => p.category == PartCategory.HairShadow && p.renderer.name == "TestHairShadow"));
                    var none = Pixels(s);
                    s.State.face.bangs = 1;
                    var full = Pixels(s);
                    s.State.face.bangs = 0.05f;
                    var little = Pixels(s);
                    // 線形色空間では弱い変化でも多くの画素が動くので、画素数ではなく差の合計で比べる
                    long Difference(Color32[] a, Color32[] b) => a.Select((c, i) => (long)(Mathf.Abs(c.r - b[i].r) + Mathf.Abs(c.g - b[i].g) + Mathf.Abs(c.b - b[i].b))).Sum();
                    Assert.Greater(Changed(none, full), 200);
                    Assert.Greater(Difference(none, little), 0);
                    Assert.Less(Difference(none, little), Difference(none, full) / 2);
                }
                Assert.AreEqual(1f, material.color.a, "元の材質は変えない");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void FaceLightKeepsTransparency()
        {
            using (var s = FaceSession())
            {
                // 作った直後の1枚目は縁の数画素の被り具合が後の描画と違うので、比較には2枚目以降を使う
                Pixels(s, CaptureMode.Transparent);
                var plain = Pixels(s, CaptureMode.Transparent);
                s.State.face.brightness = 1;
                var lit = Pixels(s, CaptureMode.Transparent);
                Assert.Greater(Changed(plain, lit), 100);
                var off = Enumerable.Range(0, plain.Length).Where(i => Mathf.Abs(plain[i].a - lit[i].a) > 3).ToArray();
                Assert.AreEqual(0, off.Length, "顔ライトで透過の度合いが変わりました: " + string.Join(" / ",
                    off.Take(6).Select(i => $"({i % 256},{i / 256}) {plain[i]} -> {lit[i]}")));
            }
        }

        [Test]
        public void CollidersPushBonesOut()
        {
            var shape = new PhysSim.Shape { type = 0, a = Vector3.zero, b = Vector3.zero, radius = 1 };
            var p = new Vector3(0.5f, 0, 0);
            Assert.IsTrue(PhysSim.Push(shape, ref p, 0.1f));
            Assert.AreEqual(1.1f, p.x, 0.001f);
            shape.inside = true;
            p = new Vector3(2, 0, 0);
            Assert.IsTrue(PhysSim.Push(shape, ref p, 0.1f));
            Assert.AreEqual(0.9f, p.x, 0.001f);
            var plane = new PhysSim.Shape { type = 2, a = Vector3.zero, b = Vector3.up };
            p = new Vector3(0, -1, 0);
            Assert.IsTrue(PhysSim.Push(plane, ref p, 0));
            Assert.AreEqual(0f, p.y, 0.001f);
        }
    }
}

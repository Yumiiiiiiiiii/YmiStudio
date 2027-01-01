using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using Ymi.PhotoStudio.Mcp;
using Ymi.PhotoStudio.Mmd;

namespace Ymi.PhotoStudio.Tests
{
    /// <summary>PMXの直接表示。試験用のPMXはここで自作する(第三者のモデルは使わない)。</summary>
    public class MmdNativeTests
    {
        sealed class Mat
        {
            public Vector4 diffuse = new Vector4(0.4f, 0.2f, 0, 1), edgeColor = new Vector4(0, 0, 0, 1);
            public Vector3 ambient = new Vector3(0.1f, 0.1f, 0.1f);
            public byte flags;
            public float edgeSize = 1;
            public int texture = -1, faces;
        }

        /// <summary>PMX 2.0 の並びをそのまま書く。読み込み側のコードは使わない。</summary>
        sealed class Pmx
        {
            public int vertexSize = 2, indexSize = 1, extraUv;
            public readonly List<(Vector3 position, Vector2 uv, int bone)> vertices = new List<(Vector3, Vector2, int)>();
            public readonly List<int> indices = new List<int>();
            public readonly List<string> textures = new List<string>();
            public readonly List<Mat> materials = new List<Mat>();
            public readonly List<(string name, int parent, Vector3 position)> bones = new List<(string, int, Vector3)>();
            public readonly List<(string name, byte type, int count, Action<BinaryWriter, Pmx> body)> morphs =
                new List<(string, byte, int, Action<BinaryWriter, Pmx>)>();

            public Pmx()
            {
                bones.Add(("センター", -1, Vector3.zero));
            }

            /// <summary>-Z(MMDの正面)を向いた四角形。手前から見て左右は x0〜x1。</summary>
            public Pmx Quad(float x0, float x1, float y0, float y1, Mat material, int bone = 0, float z = 0)
            {
                var start = vertices.Count;
                vertices.Add((new Vector3(x0, y1, z), new Vector2(0, 0), bone));
                vertices.Add((new Vector3(x1, y1, z), new Vector2(1, 0), bone));
                vertices.Add((new Vector3(x1, y0, z), new Vector2(1, 1), bone));
                vertices.Add((new Vector3(x0, y0, z), new Vector2(0, 1), bone));
                foreach (var i in new[] { 0, 1, 2, 0, 2, 3 }) indices.Add(start + i);
                material.faces = 6;
                materials.Add(material);
                return this;
            }

            public static void Index(BinaryWriter w, int size, int value)
            {
                if (size == 1) w.Write(unchecked((byte)value)); else if (size == 2) w.Write(unchecked((ushort)value)); else w.Write(value);
            }

            static void V(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
            static void V(BinaryWriter w, Vector4 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); w.Write(v.w); }
            static void Text(BinaryWriter w, string s) { var b = Encoding.UTF8.GetBytes(s); w.Write(b.Length); w.Write(b); }

            public byte[] Bytes()
            {
                var stream = new MemoryStream();
                var w = new BinaryWriter(stream);
                w.Write(Encoding.ASCII.GetBytes("PMX "));
                w.Write(2.0f);
                w.Write((byte)8);
                foreach (var b in new[] { 1, extraUv, vertexSize, indexSize, indexSize, indexSize, indexSize, indexSize }) w.Write((byte)b);
                Text(w, "試験モデル"); Text(w, ""); Text(w, ""); Text(w, "");
                w.Write(vertices.Count);
                foreach (var v in vertices)
                {
                    V(w, v.position); V(w, new Vector3(0, 0, -1)); w.Write(v.uv.x); w.Write(v.uv.y);
                    for (int i = 0; i < extraUv * 4; i++) w.Write(9f);
                    w.Write((byte)0); Index(w, indexSize, v.bone); w.Write(1f);
                }
                w.Write(indices.Count);
                foreach (var i in indices) Index(w, vertexSize, i);
                w.Write(textures.Count);
                foreach (var t in textures) Text(w, t);
                w.Write(materials.Count);
                for (int i = 0; i < materials.Count; i++)
                {
                    var m = materials[i];
                    Text(w, "材質" + i); Text(w, "");
                    V(w, m.diffuse); V(w, Vector3.zero); w.Write(0f); V(w, m.ambient);
                    w.Write(m.flags); V(w, m.edgeColor); w.Write(m.edgeSize);
                    Index(w, indexSize, m.texture); Index(w, indexSize, -1); w.Write((byte)0);
                    w.Write((byte)0); Index(w, indexSize, -1);
                    Text(w, ""); w.Write(m.faces);
                }
                w.Write(bones.Count);
                foreach (var b in bones)
                {
                    Text(w, b.name); Text(w, ""); V(w, b.position); Index(w, indexSize, b.parent);
                    w.Write(0); w.Write((ushort)0x001E); V(w, Vector3.up);
                }
                w.Write(morphs.Count);
                foreach (var m in morphs)
                {
                    Text(w, m.name); Text(w, ""); w.Write((byte)4); w.Write(m.type); w.Write(m.count);
                    m.body(w, this);
                }
                return stream.ToArray();
            }
        }

        readonly List<string> folders = new List<string>();

        string Save(Pmx pmx)
        {
            var folder = PathGuard.DataRoot + "/native-test-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(folder);
            folders.Add(folder);
            File.WriteAllBytes(folder + "/model.pmx", pmx.Bytes());
            return folder + "/model.pmx";
        }

        [TearDown]
        public void Clean()
        {
            foreach (var f in folders) if (Directory.Exists(f)) Directory.Delete(f, true);
            folders.Clear();
        }

        /// <summary>カメラの向きに関係なく画素を比べられるように、中央と隅の色を返す。</summary>
        static (Color32 center, Color32 corner, Color32[] all) Shot(MmdViewer viewer, float frame = 0, IDictionary<string, float> morphs = null)
        {
            viewer.Pose(frame, morphs);
            var image = viewer.Render(frame, 128, 128);
            try { return (image.GetPixel(64, 64), image.GetPixel(2, 2), image.GetPixels32()); }
            finally { UnityEngine.Object.DestroyImmediate(image); }
        }

        static void Near(Color32 actual, int r, int g, int b, int tolerance = 2)
        {
            Assert.That((int)actual.r, Is.EqualTo(r).Within(tolerance), "r " + actual);
            Assert.That((int)actual.g, Is.EqualTo(g).Within(tolerance), "g " + actual);
            Assert.That((int)actual.b, Is.EqualTo(b).Within(tolerance), "b " + actual);
        }

        static Mat White(float alpha = 1) => new Mat { diffuse = new Vector4(0, 0, 0, alpha), ambient = Vector3.one };

        [Test]
        public void ColorIsBlendedInGammaSpaceInMaterialOrder()
        {
            // 0.1 + (0.4, 0.2, 0) * 154/255
            using (var viewer = MmdViewer.Open(Save(new Pmx().Quad(-5, 5, 0, 10, new Mat()))))
            {
                viewer.Background = new Color32(40, 80, 120, 255);
                var shot = Shot(viewer);
                Near(shot.corner, 40, 80, 120, 1);
                Near(shot.center, 87, 56, 26, 1);
            }
            using (var viewer = MmdViewer.Open(Save(new Pmx().Quad(-5, 5, 0, 10, new Mat()).Quad(-5, 5, 0, 10, White(0.5f)))))
                Near(Shot(viewer).center, 171, 156, 140);
            using (var viewer = MmdViewer.Open(Save(new Pmx().Quad(-5, 5, 0, 10, White(0.5f)).Quad(-5, 5, 0, 10, new Mat()))))
                Near(Shot(viewer).center, 87, 56, 26);
        }

        [Test]
        public void SingleSidedFacesAreCulledFromBehind()
        {
            foreach (var flags in new byte[] { 0, 1 })
                using (var viewer = MmdViewer.Open(Save(new Pmx().Quad(-5, 5, 0, 10, new Mat { flags = flags }))))
                {
                    viewer.Yaw = 180;
                    var shot = Shot(viewer);
                    if (flags == 0) Near(shot.center, 255, 255, 255, 0);
                    else Assert.Less(shot.center.b, 200);
                }
        }

        static byte[] Bmp(int width, int height, Func<int, int, Color32> topDownPixel)
        {
            var stride = (width * 3 + 3) / 4 * 4;
            var data = new byte[54 + stride * height];
            data[0] = (byte)'B'; data[1] = (byte)'M';
            BitConverter.GetBytes(54).CopyTo(data, 10);
            BitConverter.GetBytes(40).CopyTo(data, 14);
            BitConverter.GetBytes(width).CopyTo(data, 18);
            BitConverter.GetBytes(height).CopyTo(data, 22);
            BitConverter.GetBytes((ushort)24).CopyTo(data, 28);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    var c = topDownPixel(x, y);
                    var at = 54 + stride * (height - 1 - y) + x * 3;
                    data[at] = c.b; data[at + 1] = c.g; data[at + 2] = c.r;
                }
            return data;
        }

        static readonly Color32 Red = new Color32(255, 0, 0, 255), Blue = new Color32(0, 0, 255, 255);

        [Test]
        public void TextureTopStaysAtTheTop()
        {
            var pmx = new Pmx().Quad(-5, 5, 0, 10, new Mat { diffuse = new Vector4(0, 0, 0, 1), ambient = Vector3.one, texture = 0 });
            pmx.textures.Add("tex\\a.bmp");
            var path = Save(pmx);
            Directory.CreateDirectory(Path.GetDirectoryName(path) + "/tex");
            File.WriteAllBytes(Path.GetDirectoryName(path) + "/tex/a.bmp", Bmp(8, 8, (x, y) => y < 4 ? Red : Blue));
            using (var viewer = MmdViewer.Open(path))
            {
                Assert.IsEmpty(viewer.Warnings.Where(w => w.Contains("テクスチャ")));
                var shot = Shot(viewer);
                Near(shot.all[64 + 128 * 90], 255, 0, 0);
                Near(shot.all[64 + 128 * 38], 0, 0, 255);
            }
        }

        [Test]
        public void TextureDecodersKeepOrientation()
        {
            foreach (var descriptor in new byte[] { 0x00, 0x20 })
            {
                // 2x2 の RLE TGA。ファイル内の先頭2画素が赤、続く2画素が青
                var tga = new byte[] { 0, 0, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 2, 0, 24, descriptor, 0x81, 0, 0, 255, 0x81, 255, 0, 0 };
                var image = MmdImage.Decode(tga);
                var bottom = (Color32)image.GetPixel(0, 0);
                UnityEngine.Object.DestroyImmediate(image);
                Assert.AreEqual(descriptor == 0 ? Red : Blue, bottom);
            }
            var bmp = MmdImage.Decode(Bmp(2, 2, (x, y) => y == 0 ? Red : Blue));
            Assert.AreEqual(Red, (Color32)bmp.GetPixel(0, 1));
            UnityEngine.Object.DestroyImmediate(bmp);
            var broken = Bmp(2, 2, (x, y) => Red);
            BitConverter.GetBytes(100000).CopyTo(broken, 18);
            Assert.Throws<InvalidDataException>(() => MmdImage.Decode(broken));
            Assert.Throws<InvalidDataException>(() => MmdImage.Decode(Bmp(2, 2, (x, y) => Red).Take(56).ToArray()));
        }

        [Test]
        public void TexturePathsCannotLeaveTheModelFolder()
        {
            var path = Save(new Pmx().Quad(-5, 5, 0, 10, new Mat()));
            var folder = Path.GetDirectoryName(path);
            Assert.IsNotNull(MmdImage.Resolve(folder, "model.pmx"));
            foreach (var bad in new[] { "../" + Path.GetFileName(folder) + "/model.pmx", path, "/model.pmx", "C:model.pmx", "\\\\server\\share\\a.bmp" })
                Assert.IsNull(MmdImage.Resolve(folder, bad), bad);
        }

        [Test]
        public void VertexGroupBoneMaterialAndUvMorphsApply()
        {
            var pmx = new Pmx().Quad(-1, 1, 4, 6, new Mat());
            pmx.bones.Add(("右腕", 0, new Vector3(0, 5, 0)));
            for (int i = 0; i < 4; i++) pmx.vertices[i] = (pmx.vertices[i].position, pmx.vertices[i].uv, 1);
            pmx.morphs.Add(("上げる", 1, 4, (w, p) => { for (int i = 0; i < 4; i++) { Pmx.Index(w, p.vertexSize, i); w.Write(0f); w.Write(3f); w.Write(0f); } }));
            pmx.morphs.Add(("まとめ", 0, 1, (w, p) => { Pmx.Index(w, p.indexSize, 0); w.Write(0.5f); }));
            pmx.morphs.Add(("ずらす", 2, 1, (w, p) => { Pmx.Index(w, p.indexSize, 1); w.Write(2f); w.Write(0f); w.Write(0f); w.Write(0f); w.Write(0f); w.Write(0f); w.Write(1f); }));
            pmx.morphs.Add(("透明", 8, 1, (w, p) =>
            {
                Pmx.Index(w, p.indexSize, -1); w.Write((byte)0);
                for (int i = 0; i < 28; i++) w.Write(i == 3 ? 0f : 1f);
            }));
            pmx.morphs.Add(("UV", 3, 1, (w, p) => { Pmx.Index(w, p.vertexSize, 0); w.Write(0.25f); w.Write(0.25f); w.Write(0f); w.Write(0f); }));
            var path = Save(pmx);
            var read = MmdModel.Read(path);
            CollectionAssert.AreEqual(new[] { 1, 0, 2, 8, 3 }, read.morphs.Select(m => (int)m.type));
            using (var viewer = MmdViewer.Open(path))
            {
                Vector3[] Baked(IDictionary<string, float> morphs)
                {
                    viewer.Pose(0, morphs);
                    var mesh = new Mesh();
                    viewer.Renderer.BakeMesh(mesh);
                    var result = mesh.vertices;
                    UnityEngine.Object.DestroyImmediate(mesh);
                    return result;
                }
                var rest = Baked(null);
                // MMD の (-1, 6, 0) は Unity では (0.08, 0.48, 0)
                Assert.Less((rest[0] - new Vector3(0.08f, 0.48f, 0)).magnitude, 1e-5f);
                Assert.Less((Baked(new Dictionary<string, float> { { "上げる", 1 } })[0] - rest[0] - new Vector3(0, 0.24f, 0)).magnitude, 1e-5f);
                Assert.Less((Baked(new Dictionary<string, float> { { "まとめ", 1 } })[0] - rest[0] - new Vector3(0, 0.12f, 0)).magnitude, 1e-5f);
                Assert.Less((Baked(new Dictionary<string, float> { { "ずらす", 1 } })[0] - rest[0] - new Vector3(-0.16f, 0, 0)).magnitude, 1e-5f);
                Assert.Less((Baked(null)[0] - rest[0]).magnitude, 1e-5f);

                var normal = Shot(viewer).all;
                var hidden = Shot(viewer, 0, new Dictionary<string, float> { { "透明", 1 } }).all;
                Assert.IsTrue(hidden.All(c => c.r == 255 && c.g == 255 && c.b == 255));
                CollectionAssert.AreEqual(normal, Shot(viewer).all);
                Shot(viewer, 0, new Dictionary<string, float> { { "UV", 1 } });
                Assert.AreEqual(new Vector2(0.25f, 0.75f), viewer.Renderer.sharedMesh.uv[0]);
                Shot(viewer);
                Assert.AreEqual(new Vector2(0, 1), viewer.Renderer.sharedMesh.uv[0]);
            }
        }

        [Test]
        public void MotionMovesBonesAndSeekingBackReproducesTheImage()
        {
            var pmx = new Pmx().Quad(-1, 1, 4, 6, new Mat { flags = 0x10 });
            var motion = new VmdMotion();
            motion.bones["センター"] = new List<BoneKey>
            {
                new BoneKey { frame = 0, rotation = Quaternion.identity },
                new BoneKey { frame = 30, position = new Vector3(3, 0, 0), rotation = Quaternion.identity },
            };
            motion.lastFrame = 30;
            using (var viewer = MmdViewer.Open(Save(pmx)))
            {
                viewer.Motion = motion;
                var first = Shot(viewer).all;
                var moved = Shot(viewer, 30).all;
                CollectionAssert.AreNotEqual(first, moved);
                CollectionAssert.AreEqual(first, Shot(viewer).all);
            }
        }

        [Test]
        public void NativeRulesKeepIkOnUnlessTheMotionTurnsItOff()
        {
            var model = new MmdModel();
            void Bone(string name, int parent, float y, float z = 0) =>
                model.bones.Add(new MmdModel.Bone { name = name, vmdName = name, parent = parent, position = new Vector3(0, y, z) });
            Bone("根", -1, 0);
            Bone("a", 0, 10); Bone("b", 1, 5, -0.15f); Bone("c", 2, 0);
            Bone("足IK", 0, 0);
            model.bones[4].ik = new MmdSkeleton.Ik { target = 3, iterations = 40, limit = 1, links = new[] { new MmdSkeleton.Link { bone = 2 }, new MmdSkeleton.Link { bone = 1 } } };
            var skeleton = model.BuildSkeleton();
            var motion = new VmdMotion();
            motion.bones["足IK"] = new List<BoneKey> { new BoneKey { position = new Vector3(0, 3, 0), rotation = Quaternion.identity } };
            Assert.Less(Vector3.Distance(MmdPose.Evaluate(skeleton, motion, 0, false, 3).position[3], new Vector3(0, 3, 0)), 0.05f);
            var off = new PropertyKey();
            off.ik["足IK"] = false;
            motion.properties.Add(off);
            Assert.Less(Vector3.Distance(MmdPose.Evaluate(skeleton, motion, 0, false, 3).position[3], Vector3.zero), 1e-4f);
        }

        [Test]
        public void BrokenModelsAreRejectedAndNothingIsLeftBehind()
        {
            var live = Stage.LiveCount;
            var bytes = new Pmx().Quad(-5, 5, 0, 10, new Mat()).Bytes();
            foreach (var length in new[] { 10, 40, bytes.Length / 2, bytes.Length - 3 })
                Assert.Throws<InvalidDataException>(() => MmdModel.Read(bytes.Take(length).ToArray()), "長さ " + length);
            var bad = new Pmx().Quad(-5, 5, 0, 10, new Mat());
            bad.indices[0] = 99;
            var path = Save(bad);
            Assert.Throws<InvalidDataException>(() => MmdViewer.Open(path));
            using (MmdViewer.Open(Save(new Pmx().Quad(-5, 5, 0, 10, new Mat())))) Assert.AreEqual(live + 1, Stage.LiveCount);
            Assert.AreEqual(live, Stage.LiveCount);
        }

        [Test]
        public void IndexSizesAndExtraUvsAreRead()
        {
            foreach (var size in new[] { 1, 2, 4 })
            {
                var pmx = new Pmx { vertexSize = size, indexSize = size, extraUv = size == 4 ? 4 : size - 1 }.Quad(-5, 5, 0, 10, new Mat());
                pmx.morphs.Add(("番兵", 1, 1, (w, p) => { Pmx.Index(w, p.vertexSize, 3); w.Write(1f); w.Write(2f); w.Write(3f); }));
                var model = MmdModel.Read(pmx.Bytes());
                Assert.AreEqual(6, model.indices.Count);
                Assert.AreEqual("センター", model.bones[0].name);
                Assert.AreEqual((3, new Vector3(1, 2, 3)), model.morphs[0].vertices[0]);
            }
        }

        [Test]
        public void AnUnreadableTexturePathDoesNotStopTheModel()
        {
            var pmx = new Pmx().Quad(-5, 5, 0, 10, new Mat { texture = 0 });
            pmx.textures.Add(new string('a', 600) + ".bmp");
            using (var viewer = MmdViewer.Open(Save(pmx)))
                Assert.IsTrue(viewer.Warnings.Any(w => w.Contains("テクスチャ")));
        }

        [Test]
        public void McpReturnsAnImage()
        {
            var path = Save(new Pmx().Quad(-5, 5, 0, 10, new Mat()));
            var tool = McpTools.All.First(t => t.name == "mmd_native_capture");
            var result = tool.run(new Args(new JObject { ["model"] = path, ["width"] = 128, ["height"] = 128 }));
            Assert.AreEqual("image/png", result.mime);
            Assert.Greater(result.image.Length, 100);
            Assert.AreEqual(false, (bool)result.data["physics"]);
        }
    }
}

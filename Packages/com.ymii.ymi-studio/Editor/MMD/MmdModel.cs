using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>PMX 2.0/2.1 と PMD の読み込み。座標はMMDのまま持つ。</summary>
    public sealed class MmdModel
    {
        public sealed class Bone
        {
            public string name;
            public Vector3 position;
            public int parent = -1, append = -1;
            public float appendRatio;
            public bool appendRotate, appendMove;
        }

        public sealed class Vertex
        {
            public Vector3 position, normal;
            public Vector2 uv;
            public int[] bones = { 0, 0, 0, 0 };
            public float[] weights = { 1, 0, 0, 0 };
        }

        public sealed class Material
        {
            public string name, texture;
            public Color diffuse = Color.white;
            public bool doubleSided;
            public int indexCount;
        }

        public sealed class VertexMorph { public string name; public readonly List<(int vertex, Vector3 offset)> offsets = new List<(int, Vector3)>(); }

        public string name = "";
        public readonly List<Vertex> vertices = new List<Vertex>();
        public readonly List<int> indices = new List<int>();
        public readonly List<Material> materials = new List<Material>();
        public readonly List<Bone> bones = new List<Bone>();
        public readonly List<string> morphNames = new List<string>();
        public readonly List<VertexMorph> vertexMorphs = new List<VertexMorph>();
        public readonly List<string> warnings = new List<string>();

        public const long MaxBytes = 512L << 20;

        public static MmdModel Read(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists) throw new FileNotFoundException("モデルがありません: " + path);
            if (info.Length > MaxBytes) throw new InvalidDataException("モデルが大きすぎます。");
            var data = File.ReadAllBytes(path);
            return Read(data);
        }

        public static MmdModel Read(byte[] data)
        {
            if (data.Length < 8) throw new InvalidDataException("PMX/PMDではありません。");
            var magic = Encoding.ASCII.GetString(data, 0, 4);
            try
            {
                using (var r = new BinaryReader(new MemoryStream(data, false)))
                {
                    if (magic == "PMX ") return Pmx(r);
                    if (magic.StartsWith("Pmd")) return Pmd(r);
                }
            }
            catch (EndOfStreamException) { throw new InvalidDataException("モデルが途中で切れています。"); }
            throw new InvalidDataException("PMX/PMDではありません。");
        }

        /// <summary>リターゲットの元にする骨格。腕の下がりはモデルから測る。</summary>
        public MmdSkeleton Skeleton()
        {
            var s = new MmdSkeleton();
            foreach (var b in bones) s.Add(b.name, b.parent, b.position, b.append, b.appendRatio, b.appendRotate, b.appendMove);
            var arm = s.Find("左腕"); var elbow = s.Find("左ひじ");
            if (arm >= 0 && elbow >= 0)
            {
                var d = s.bones[elbow].rest - s.bones[arm].rest;
                s.armAngle = Mathf.Atan2(-d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            }
            if (s.Find("左足") < 0 || s.LegLength < 0.1f) throw new InvalidDataException("脚のボーン(左足・左ひざ・左足首)がありません。");
            return s;
        }

        // ---- 共通 ----

        static float F(BinaryReader r)
        {
            var v = r.ReadSingle();
            return float.IsNaN(v) || float.IsInfinity(v) ? 0 : v;
        }
        static Vector2 V2(BinaryReader r) => new Vector2(F(r), F(r));
        static Vector3 V3(BinaryReader r) => new Vector3(F(r), F(r), F(r));
        static Vector4 V4(BinaryReader r) => new Vector4(F(r), F(r), F(r), F(r));

        static void Skip(BinaryReader r, long n)
        {
            if (n < 0 || r.BaseStream.Position + n > r.BaseStream.Length) throw new EndOfStreamException();
            r.BaseStream.Position += n;
        }

        static int Count(BinaryReader r, int count, int minimumRecord)
        {
            if (count < 0 || (long)count * minimumRecord > r.BaseStream.Length - r.BaseStream.Position)
                throw new InvalidDataException("モデルが壊れています(件数が異常です)。");
            return count;
        }

        // ---- PMX ----

        static MmdModel Pmx(BinaryReader r)
        {
            var m = new MmdModel();
            Skip(r, 4);
            var version = F(r);
            var globals = r.ReadBytes(r.ReadByte());
            if (globals.Length < 8) throw new InvalidDataException("PMXのヘッダーが壊れています。");
            var encoding = globals[0] == 0 ? Encoding.Unicode : Encoding.UTF8;
            int uvs = globals[1], vi = globals[2], ti = globals[3], mi = globals[4], bi = globals[5], moi = globals[6], ri = globals[7];

            string Text()
            {
                var n = Count(r, r.ReadInt32(), 1);
                return encoding.GetString(r.ReadBytes(n));
            }
            int Index(int size) => size == 1 ? r.ReadSByte() : size == 2 ? r.ReadInt16() : r.ReadInt32();
            int VertexIndex() => vi == 1 ? r.ReadByte() : vi == 2 ? r.ReadUInt16() : r.ReadInt32();

            m.name = Text(); Text(); Text(); Text();

            var sdef = false;
            for (int i = 0, n = Count(r, r.ReadInt32(), 38); i < n; i++)
            {
                var v = new Vertex { position = V3(r), normal = V3(r), uv = V2(r) };
                Skip(r, 16 * uvs);
                var type = r.ReadByte();
                if (type == 0) v.bones[0] = Index(bi);
                else if (type == 1 || type == 3)
                {
                    v.bones[0] = Index(bi); v.bones[1] = Index(bi);
                    v.weights[0] = F(r); v.weights[1] = 1 - v.weights[0];
                    if (type == 3) { Skip(r, 36); sdef = true; }
                }
                else
                {
                    for (int k = 0; k < 4; k++) v.bones[k] = Index(bi);
                    for (int k = 0; k < 4; k++) v.weights[k] = F(r);
                    if (type == 4) sdef = true;
                }
                Skip(r, 4);   // エッジ倍率
                m.vertices.Add(v);
            }
            if (sdef) m.warnings.Add("SDEF/QDEFの頂点は通常のスキニング(BDEF)に置き換えました。ねじれる関節の形が元と異なります。");

            for (int i = 0, n = Count(r, r.ReadInt32(), vi); i < n; i++) m.indices.Add(VertexIndex());

            var textures = new List<string>();
            for (int i = 0, n = Count(r, r.ReadInt32(), 4); i < n; i++) textures.Add(Text());

            for (int i = 0, n = Count(r, r.ReadInt32(), 40); i < n; i++)
            {
                var material = new Material { name = Text() };
                Text();
                var d = V4(r);
                material.diffuse = new Color(d.x, d.y, d.z, d.w);
                Skip(r, 12 + 4 + 12);
                material.doubleSided = (r.ReadByte() & 1) != 0;
                Skip(r, 16 + 4);
                var texture = Index(ti);
                material.texture = texture >= 0 && texture < textures.Count ? textures[texture] : null;
                Index(ti);
                r.ReadByte();                          // 環境テクスチャの合成方法
                if (r.ReadByte() == 0) Index(ti); else r.ReadByte();
                Text();
                material.indexCount = r.ReadInt32();
                m.materials.Add(material);
            }

            for (int i = 0, n = Count(r, r.ReadInt32(), 20); i < n; i++)
            {
                var bone = new Bone { name = MmdText.Normalize(Text()) };
                Text();
                bone.position = V3(r);
                bone.parent = Index(bi);
                Skip(r, 4);
                var flags = r.ReadUInt16();
                if ((flags & 0x0001) != 0) Index(bi); else Skip(r, 12);
                if ((flags & 0x0300) != 0)
                {
                    bone.append = Index(bi);
                    bone.appendRatio = F(r);
                    bone.appendRotate = (flags & 0x0100) != 0;
                    bone.appendMove = (flags & 0x0200) != 0;
                }
                if ((flags & 0x0400) != 0) Skip(r, 12);
                if ((flags & 0x0800) != 0) Skip(r, 24);
                if ((flags & 0x2000) != 0) Skip(r, 4);
                if ((flags & 0x0020) != 0)
                {
                    Index(bi); Skip(r, 8);
                    for (int k = 0, links = Count(r, r.ReadInt32(), 1); k < links; k++)
                    {
                        Index(bi);
                        if (r.ReadByte() != 0) Skip(r, 24);
                    }
                }
                m.bones.Add(bone);
            }

            for (int i = 0, n = Count(r, r.ReadInt32(), 10); i < n; i++)
            {
                var name = MmdText.Normalize(Text());
                Text();
                r.ReadByte();
                var type = r.ReadByte();
                var count = Count(r, r.ReadInt32(), 1);
                m.morphNames.Add(name);
                var vertexMorph = type == 1 ? new VertexMorph { name = name } : null;
                for (int k = 0; k < count; k++)
                {
                    switch (type)
                    {
                        case 0: case 9: Index(moi); Skip(r, 4); break;
                        case 1: vertexMorph.offsets.Add((VertexIndex(), V3(r))); break;
                        case 2: Index(bi); Skip(r, 28); break;
                        case 3: case 4: case 5: case 6: case 7: VertexIndex(); Skip(r, 16); break;
                        case 8: Index(mi); Skip(r, 1 + 112); break;
                        case 10: Index(ri); Skip(r, 25); break;
                        default: throw new InvalidDataException("未対応のモーフ種類です: " + type);
                    }
                }
                if (vertexMorph != null) m.vertexMorphs.Add(vertexMorph);
            }
            if (version > 2.05f) m.warnings.Add("PMX 2.1の拡張(SoftBodyなど)は読み込みません。");
            m.warnings.Add("剛体とJoint(物理演算)は読み込みません。");
            return m;
        }

        // ---- PMD ----

        static MmdModel Pmd(BinaryReader r)
        {
            var m = new MmdModel();
            Skip(r, 3 + 4);
            m.name = MmdText.Fixed(r.ReadBytes(20));
            Skip(r, 256);
            for (int i = 0, n = Count(r, r.ReadInt32(), 38); i < n; i++)
            {
                var v = new Vertex { position = V3(r), normal = V3(r), uv = V2(r) };
                v.bones[0] = r.ReadUInt16(); v.bones[1] = r.ReadUInt16();
                v.weights[0] = r.ReadByte() / 100f; v.weights[1] = 1 - v.weights[0];
                r.ReadByte();
                m.vertices.Add(v);
            }
            for (int i = 0, n = Count(r, r.ReadInt32(), 2); i < n; i++) m.indices.Add(r.ReadUInt16());
            for (int i = 0, n = Count(r, r.ReadInt32(), 70); i < n; i++)
            {
                var d = V4(r);
                var material = new Material { name = "material" + i, diffuse = new Color(d.x, d.y, d.z, d.w) };
                Skip(r, 4 + 12 + 12 + 1 + 1);
                material.indexCount = r.ReadInt32();
                var texture = MmdText.Fixed(r.ReadBytes(20)).Split('*')[0];
                material.texture = string.IsNullOrEmpty(texture) || texture.EndsWith(".sph") || texture.EndsWith(".spa") ? null : texture;
                material.doubleSided = d.w < 1;
                m.materials.Add(material);
            }
            for (int i = 0, n = Count(r, r.ReadUInt16(), 39); i < n; i++)
            {
                var bone = new Bone { name = MmdText.Normalize(MmdText.Fixed(r.ReadBytes(20))) };
                bone.parent = r.ReadInt16();
                Skip(r, 2 + 1 + 2);
                bone.position = V3(r);
                m.bones.Add(bone);
            }
            for (int i = 0, n = Count(r, r.ReadUInt16(), 11); i < n; i++)
            {
                Skip(r, 4);
                var links = r.ReadByte();
                Skip(r, 2 + 4 + 2 * links);
            }
            var baseOffsets = new List<int>();
            for (int i = 0, n = Count(r, r.ReadUInt16(), 25); i < n; i++)
            {
                var name = MmdText.Normalize(MmdText.Fixed(r.ReadBytes(20)));
                var count = Count(r, r.ReadInt32(), 16);
                var category = r.ReadByte();
                var morph = new VertexMorph { name = name };
                for (int k = 0; k < count; k++)
                {
                    var vertex = r.ReadInt32();
                    var offset = V3(r);
                    // 種類0(base)は頂点の一覧。ほかのモーフはその一覧の番号で指す
                    if (category == 0) baseOffsets.Add(vertex);
                    else if (vertex >= 0 && vertex < baseOffsets.Count) morph.offsets.Add((baseOffsets[vertex], offset));
                }
                if (category != 0) { m.morphNames.Add(name); m.vertexMorphs.Add(morph); }
            }
            m.warnings.Add("PMDの付与・IK設定・剛体は読み込みません。");
            return m;
        }
    }
}

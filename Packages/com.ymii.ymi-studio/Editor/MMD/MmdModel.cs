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
            public string vmdName;
            public int layer;
            public bool afterPhysics, localAppend;
            public MmdSkeleton.Ik ik;
        }

        public sealed class Vertex
        {
            public Vector3 position, normal;
            public Vector2 uv;
            public int[] bones = { 0, 0, 0, 0 };
            public float[] weights = { 1, 0, 0, 0 };
            public float edgeScale = 1;
            public int deform;                  // PMXの変形方式 0..2=BDEF 3=SDEF 4=QDEF
            public Vector3 sdefC, sdefR0, sdefR1;
        }

        public enum ShapeType { Sphere = 0, Box = 1, Capsule = 2 }
        public enum BodyMode { FollowBone = 0, Physics = 1, PhysicsAligned = 2 }

        public sealed class RigidBody
        {
            public string name;
            public int bone = -1, group, mask;   // mask は衝突する相手のグループのビット
            public ShapeType shape;
            public Vector3 size, position, rotation;   // MMDの座標。回転はラジアン
            public float mass, linearDamping, angularDamping, restitution, friction;
            public BodyMode mode;
        }

        public sealed class Joint
        {
            public string name;
            public int type, bodyA = -1, bodyB = -1;
            public Vector3 position, rotation, moveLower, moveUpper, turnLower, turnUpper, moveSpring, turnSpring;
        }

        public sealed class Material
        {
            public string name, texture;
            public Color diffuse = Color.white;
            public bool doubleSided;
            public int indexCount;
            public Color ambient = new Color(0.4f, 0.4f, 0.4f), specular = Color.black, edgeColor = Color.black;
            public float specularPower, edgeSize;
            public bool edge;
            public string sphere, toon;
            public int sphereMode;             // 1=乗算 2=加算
            public int sharedToon = -1;        // MMD付属のトゥーン番号(画像は同梱できないので色を作る)
        }

        public enum MorphType { Group = 0, Vertex = 1, Bone = 2, Uv = 3, Material = 8, Flip = 9, Impulse = 10 }

        public sealed class MaterialOffset
        {
            public int material;                 // -1 はすべて
            public bool add;
            public Vector4 diffuse, edgeColor, texture, sphere, toon;
            public Vector3 specular, ambient;
            public float power, edgeSize;
        }

        public sealed class Morph
        {
            public string name, vmdName;
            public MorphType type;
            public readonly List<(int morph, float ratio)> group = new List<(int, float)>();
            public readonly List<(int vertex, Vector3 offset)> vertices = new List<(int, Vector3)>();
            public readonly List<(int bone, Vector3 move, Quaternion turn)> bones = new List<(int, Vector3, Quaternion)>();
            public readonly List<(int vertex, Vector2 offset)> uvs = new List<(int, Vector2)>();
            public readonly List<MaterialOffset> materials = new List<MaterialOffset>();
        }

        public readonly List<Morph> morphs = new List<Morph>();
        public readonly List<RigidBody> rigidBodies = new List<RigidBody>();
        public readonly List<Joint> joints = new List<Joint>();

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
                    if (magic == "PMX ") return Shallow(Pmx(r));
                    if (magic.StartsWith("Pmd")) return Shallow(Pmd(r));
                }
            }
            catch (EndOfStreamException) { throw new InvalidDataException("モデルが途中で切れています。"); }
            throw new InvalidDataException("PMX/PMDではありません。");
        }

        /// <summary>リターゲットの元にする骨格。腕の下がりはモデルから測る。</summary>
        public MmdSkeleton Skeleton()
        {
            var s = BuildSkeleton();
            if (s.Find("左足") < 0 || s.LegLength < 0.1f) throw new InvalidDataException("脚のボーン(左足・左ひざ・左足首)がありません。");
            return s;
        }

        /// <summary>脚の無いモデル(小物・ステージ)にも使える骨格。</summary>
        public MmdSkeleton BuildSkeleton()
        {
            var s = new MmdSkeleton();
            foreach (var b in bones) s.Add(b.name, b.parent, b.position, b.append, b.appendRatio, b.appendRotate, b.appendMove);
            // 壊れた参照(範囲外・親子の循環)は外してから使う
            var n = s.bones.Count;
            for (int i = 0; i < n; i++)
            {
                var bone = s.bones[i];
                var source = bones[i];
                bone.vmdName = source.vmdName;
                bone.layer = source.layer;
                bone.afterPhysics = source.afterPhysics;
                bone.localAppend = source.localAppend;
                if (bone.parent < -1 || bone.parent >= n) bone.parent = -1;
                if (bone.append < -1 || bone.append >= n) bone.append = -1;
                var chain = source.ik;
                if (chain != null && chain.target >= 0 && chain.target < n && chain.links.Length > 0 && chain.links.All(l => l.bone >= 0 && l.bone < n))
                {
                    bone.ik = chain;
                    s.HasIk = true;
                }
                s.bones[i] = bone;
            }
            for (int i = 0; i < n; i++)
            {
                var steps = 0;
                for (var p = s.bones[i].parent; p >= 0 && steps <= n; p = s.bones[p].parent) steps++;
                if (steps <= n) continue;
                var bone = s.bones[i];
                bone.parent = -1;
                s.bones[i] = bone;
            }
            var arm = s.Find("左腕"); var elbow = s.Find("左ひじ");
            if (arm >= 0 && elbow >= 0)
            {
                var d = s.bones[elbow].rest - s.bones[arm].rest;
                s.armAngle = Mathf.Atan2(-d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            }
            return s;
        }

        // 上限は壊れたファイルで Unity を止めないためのもの。実際のモデルはこれよりずっと小さい
        public const int MaxBoneDepth = 512, MaxRigidBodies = 2000, MaxJoints = 4000;
        const float Huge = 1e7f;

        /// <summary>親子の階層は再帰でたどるので、深すぎるモデルは読まない。</summary>
        static MmdModel Shallow(MmdModel m)
        {
            var seen = new HashSet<int>();
            void Check(int start, Func<int, int> next)
            {
                // 循環は後の BuildSkeleton が切るので、同じボーンに戻ったら数えるのをやめる
                seen.Clear();
                for (var p = start; p >= 0 && p < m.bones.Count && seen.Add(p); p = next(p))
                    if (seen.Count > MaxBoneDepth + 1) throw new InvalidDataException("モデルが壊れています(ボーンの親子か付与の連なりが長すぎます)。");
            }
            for (int i = 0; i < m.bones.Count; i++)
            {
                Check(i, b => m.bones[b].parent);
                Check(i, b => m.bones[b].append);
            }
            return m;
        }

        static int Limited(int count, int max) =>
            count <= max ? count : throw new InvalidDataException($"剛体またはJointが多すぎます({count}個)。");

        // ---- 共通 ----

        static float F(BinaryReader r)
        {
            var v = r.ReadSingle();
            return float.IsNaN(v) || float.IsInfinity(v) ? 0 : Mathf.Clamp(v, -Huge, Huge);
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
                    if (type == 3) { v.sdefC = V3(r); v.sdefR0 = V3(r); v.sdefR1 = V3(r); }
                }
                else
                {
                    for (int k = 0; k < 4; k++) v.bones[k] = Index(bi);
                    for (int k = 0; k < 4; k++) v.weights[k] = F(r);

                }
                v.deform = type;
                v.edgeScale = F(r);
                m.vertices.Add(v);
            }

            for (int i = 0, n = Count(r, r.ReadInt32(), vi); i < n; i++) m.indices.Add(VertexIndex());

            var textures = new List<string>();
            for (int i = 0, n = Count(r, r.ReadInt32(), 4); i < n; i++) textures.Add(Text());

            for (int i = 0, n = Count(r, r.ReadInt32(), 40); i < n; i++)
            {
                var material = new Material { name = Text() };
                Text();
                var d = V4(r);
                material.diffuse = new Color(d.x, d.y, d.z, d.w);
                var specular = V3(r);
                material.specular = new Color(specular.x, specular.y, specular.z);
                material.specularPower = F(r);
                var ambient = V3(r);
                material.ambient = new Color(ambient.x, ambient.y, ambient.z);
                var flags = r.ReadByte();
                material.doubleSided = (flags & 0x01) != 0;
                material.edge = (flags & 0x10) != 0;
                if ((flags & 0xE0) != 0) m.warnings.Add($"{material.name}: 頂点色・点・線の描画には対応していません。");
                var edge = V4(r);
                material.edgeColor = new Color(edge.x, edge.y, edge.z, edge.w);
                material.edgeSize = F(r);
                string TextureName(int index) => index >= 0 && index < textures.Count ? textures[index] : null;
                material.texture = TextureName(Index(ti));
                material.sphere = TextureName(Index(ti));
                material.sphereMode = r.ReadByte();
                if (r.ReadByte() == 0) material.toon = TextureName(Index(ti)); else material.sharedToon = r.ReadByte();
                Text();
                material.indexCount = r.ReadInt32();
                m.materials.Add(material);
            }

            for (int i = 0, n = Count(r, r.ReadInt32(), 20); i < n; i++)
            {
                var original = Text();
                var bone = new Bone { name = MmdText.Normalize(original), vmdName = MmdText.VmdName(original) };
                Text();
                bone.position = V3(r);
                bone.parent = Index(bi);
                bone.layer = r.ReadInt32();
                var flags = r.ReadUInt16();
                bone.afterPhysics = (flags & 0x1000) != 0;
                bone.localAppend = (flags & 0x0080) != 0;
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
                    var ik = new MmdSkeleton.Ik { target = Index(bi) };
                    ik.iterations = Mathf.Clamp(r.ReadInt32(), 0, 255);
                    ik.limit = F(r);
                    var links = Count(r, r.ReadInt32(), 1);
                    if (links > 64) throw new InvalidDataException("モデルが壊れています(IKのリンクが多すぎます)。");
                    ik.links = new MmdSkeleton.Link[links];
                    for (int k = 0; k < links; k++)
                    {
                        var link = new MmdSkeleton.Link { bone = Index(bi) };
                        link.limited = r.ReadByte() != 0;
                        if (link.limited) { link.min = V3(r); link.max = V3(r); }
                        ik.links[k] = link;
                    }
                    bone.ik = ik;
                }
                m.bones.Add(bone);
            }

            for (int i = 0, n = Count(r, r.ReadInt32(), 10); i < n; i++)
            {
                var original = Text();
                var name = MmdText.Normalize(original);
                Text();
                r.ReadByte();
                var type = r.ReadByte();
                var count = Count(r, r.ReadInt32(), 1);
                m.morphNames.Add(name);
                var morph = new Morph { name = name, vmdName = MmdText.VmdName(original), type = (MorphType)type };
                var vertexMorph = type == 1 ? new VertexMorph { name = name } : null;
                for (int k = 0; k < count; k++)
                {
                    switch (type)
                    {
                        case 0: case 9: morph.group.Add((Index(moi), F(r))); break;
                        case 1:
                            var offset = (VertexIndex(), V3(r));
                            vertexMorph.offsets.Add(offset);
                            morph.vertices.Add(offset);
                            break;
                        case 2:
                            var bone = Index(bi);
                            var move = V3(r);
                            var q = V4(r);
                            var turn = new Quaternion(q.x, q.y, q.z, q.w);
                            morph.bones.Add((bone, move, q.sqrMagnitude < 1e-6f ? Quaternion.identity : turn.normalized));
                            break;
                        case 3: var uv = VertexIndex(); var shift = V4(r); morph.uvs.Add((uv, new Vector2(shift.x, shift.y))); break;
                        case 4: case 5: case 6: case 7: VertexIndex(); Skip(r, 16); break;   // 追加UVは使わない
                        case 8:
                            var target = new MaterialOffset { material = Index(mi), add = r.ReadByte() == 1 };
                            target.diffuse = V4(r); target.specular = V3(r); target.power = F(r); target.ambient = V3(r);
                            target.edgeColor = V4(r); target.edgeSize = F(r);
                            target.texture = V4(r); target.sphere = V4(r); target.toon = V4(r);
                            morph.materials.Add(target);
                            break;
                        case 10: Index(ri); Skip(r, 25); break;
                        default: throw new InvalidDataException("未対応のモーフ種類です: " + type);
                    }
                }
                m.morphs.Add(morph);
                if (vertexMorph != null) m.vertexMorphs.Add(vertexMorph);
            }
            if (version > 2.05f) m.warnings.Add("PMX 2.1の拡張(SoftBodyなど)は読み込みません。");
            // 物理の部分が壊れていても、モデルの表示と動きは使えるようにする
            try { PmxPhysics(r, m, Text, Index, bi, moi, ri); }
            catch (Exception e) when (e is IOException || e is InvalidDataException) { DropPhysics(m, e.Message); }
            NotePhysics(m);
            return m;
        }

        static void PmxPhysics(BinaryReader r, MmdModel m, Func<string> text, Func<int, int> index, int bi, int moi, int ri)
        {
            if (r.BaseStream.Position >= r.BaseStream.Length) return;
            for (int i = 0, n = Count(r, r.ReadInt32(), 13); i < n; i++)
            {
                text(); text(); r.ReadByte();
                for (int k = 0, count = Count(r, r.ReadInt32(), 2); k < count; k++) index(r.ReadByte() == 0 ? bi : moi);
            }
            for (int i = 0, n = Limited(Count(r, r.ReadInt32(), 69), MaxRigidBodies); i < n; i++)
            {
                var body = new RigidBody { name = text() };
                text();
                body.bone = index(bi);
                body.group = r.ReadByte() & 15;
                body.mask = r.ReadUInt16();
                body.shape = (ShapeType)Mathf.Min((int)r.ReadByte(), 2);
                body.size = V3(r); body.position = V3(r); body.rotation = V3(r);
                body.mass = F(r); body.linearDamping = F(r); body.angularDamping = F(r);
                body.restitution = F(r); body.friction = F(r);
                body.mode = (BodyMode)Mathf.Min((int)r.ReadByte(), 2);
                m.rigidBodies.Add(body);
            }
            for (int i = 0, n = Limited(Count(r, r.ReadInt32(), 107), MaxJoints); i < n; i++)
            {
                var joint = new Joint { name = text() };
                text();
                joint.type = r.ReadByte();
                joint.bodyA = index(ri); joint.bodyB = index(ri);
                ReadJoint(r, joint);
                m.joints.Add(joint);
            }
        }

        static void ReadJoint(BinaryReader r, Joint joint)
        {
            joint.position = V3(r); joint.rotation = V3(r);
            joint.moveLower = V3(r); joint.moveUpper = V3(r);
            joint.turnLower = V3(r); joint.turnUpper = V3(r);
            joint.moveSpring = V3(r); joint.turnSpring = V3(r);
        }

        static void PmdPhysics(BinaryReader r, MmdModel m, int faceCount)
        {
            if (r.BaseStream.Position >= r.BaseStream.Length) return;
            Skip(r, 2L * r.ReadByte());                          // 表情の表示枠
            int frames = r.ReadByte();
            Skip(r, 50L * frames);
            Skip(r, 3L * Count(r, r.ReadInt32(), 3));
            if (r.BaseStream.Position >= r.BaseStream.Length) return;
            if (r.ReadByte() != 0)                               // 英語名
                Skip(r, 20 + 256 + 20L * m.bones.Count + 20L * Math.Max(0, faceCount - 1) + 50L * frames);
            Skip(r, 1000);                                       // トゥーン画像の名前
            if (r.BaseStream.Position >= r.BaseStream.Length) return;
            var center = Math.Max(0, m.bones.FindIndex(b => b.name == "センター"));
            for (int i = 0, n = Limited(Count(r, r.ReadInt32(), 83), MaxRigidBodies); i < n; i++)
            {
                var body = new RigidBody { name = MmdText.Normalize(MmdText.Fixed(r.ReadBytes(20))) };
                int bone = r.ReadUInt16();
                body.bone = bone < m.bones.Count ? bone : -1;
                body.group = r.ReadByte() & 15;
                body.mask = r.ReadUInt16();
                body.shape = (ShapeType)Mathf.Min((int)r.ReadByte(), 2);
                body.size = V3(r); body.position = V3(r); body.rotation = V3(r);
                // PMDの位置はボーンからの相対
                var anchor = body.bone >= 0 ? body.bone : center;
                if (anchor < m.bones.Count) body.position += m.bones[anchor].position;
                body.mass = F(r); body.linearDamping = F(r); body.angularDamping = F(r);
                body.restitution = F(r); body.friction = F(r);
                body.mode = (BodyMode)Mathf.Min((int)r.ReadByte(), 2);
                m.rigidBodies.Add(body);
            }
            for (int i = 0, n = Limited(Count(r, r.ReadInt32(), 124), MaxJoints); i < n; i++)
            {
                var joint = new Joint { name = MmdText.Normalize(MmdText.Fixed(r.ReadBytes(20))), bodyA = r.ReadInt32(), bodyB = r.ReadInt32() };
                ReadJoint(r, joint);
                m.joints.Add(joint);
            }
        }

        static void DropPhysics(MmdModel m, string reason)
        {
            m.rigidBodies.Clear();
            m.joints.Clear();
            m.warnings.Add("剛体とJointを読み込めませんでした: " + reason);
        }

        static void NotePhysics(MmdModel m)
        {
            // 範囲外の参照は「なし」にして、後の処理が配列の外を読まないようにする
            foreach (var body in m.rigidBodies)
                if (body.bone < -1 || body.bone >= m.bones.Count) body.bone = -1;
            var bad = m.joints.RemoveAll(j => j.bodyA < 0 || j.bodyA >= m.rigidBodies.Count || j.bodyB < 0 || j.bodyB >= m.rigidBodies.Count);
            if (bad > 0) m.warnings.Add($"参照先の剛体が無いJointを{bad}個無視しました。");
            if (m.rigidBodies.Count > 0) m.warnings.Add($"物理演算は独自実装です(剛体 {m.rigidBodies.Count} 個・Joint {m.joints.Count} 個)。MMD本体の動きとは一致しません。");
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
                v.edgeScale = r.ReadByte() != 0 ? 0 : 1;   // 1 はこの頂点の輪郭線なし
                m.vertices.Add(v);
            }
            for (int i = 0, n = Count(r, r.ReadInt32(), 2); i < n; i++) m.indices.Add(r.ReadUInt16());
            for (int i = 0, n = Count(r, r.ReadInt32(), 70); i < n; i++)
            {
                var d = V4(r);
                var material = new Material { name = "material" + i, diffuse = new Color(d.x, d.y, d.z, d.w) };
                material.specularPower = F(r);
                var specular = V3(r);
                material.specular = new Color(specular.x, specular.y, specular.z);
                var ambient = V3(r);
                material.ambient = new Color(ambient.x, ambient.y, ambient.z);
                var toonIndex = r.ReadByte();
                material.sharedToon = toonIndex == 255 ? -1 : toonIndex;
                material.edge = r.ReadByte() != 0;
                material.edgeSize = 1;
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
                int tail = r.ReadInt16();
                var type = r.ReadByte();
                int related = r.ReadInt16();
                // 5: 回転影響下(related の回転をそのまま足す) 9: 回転連動(tail の回転を related% だけ足す)
                if (type == 5 && related >= 0) { bone.append = related; bone.appendRatio = 1; bone.appendRotate = true; }
                if (type == 9 && tail >= 0) { bone.append = tail; bone.appendRatio = related / 100f; bone.appendRotate = true; }
                bone.position = V3(r);
                m.bones.Add(bone);
            }
            for (int i = 0, n = Count(r, r.ReadUInt16(), 11); i < n; i++)
            {
                int owner = r.ReadUInt16(), target = r.ReadUInt16();
                var links = r.ReadByte();
                var ik = new MmdSkeleton.Ik { target = target, iterations = Mathf.Clamp(r.ReadUInt16(), 0, 255) };
                ik.limit = F(r) * 4;   // PMDの「制御重み」は1回の回転量の上限を4で割った値
                ik.links = new MmdSkeleton.Link[links];
                for (int k = 0; k < links; k++)
                {
                    var link = new MmdSkeleton.Link { bone = r.ReadUInt16() };
                    // PMDに角度制限は無く、MMDは名前に「ひざ」を含むボーンだけを前後の曲げに限る
                    if (link.bone < m.bones.Count && m.bones[link.bone].name.Contains("ひざ"))
                    {
                        link.limited = true;
                        link.min = new Vector3(-Mathf.PI, 0, 0);
                        link.max = new Vector3(-0.5f * Mathf.Deg2Rad, 0, 0);
                    }
                    ik.links[k] = link;
                }
                if (owner < m.bones.Count) m.bones[owner].ik = ik;
            }
            var baseOffsets = new List<int>();
            var faceCount = (int)r.ReadUInt16();
            for (int i = 0, n = Count(r, faceCount, 25); i < n; i++)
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
                if (category != 0)
                {
                    m.morphNames.Add(name);
                    m.vertexMorphs.Add(morph);
                    var full = new Morph { name = name, vmdName = name, type = MorphType.Vertex };
                    full.vertices.AddRange(morph.offsets);
                    m.morphs.Add(full);
                }
            }
            m.warnings.Add("PMDのスフィアは読み込みません。");
            try { PmdPhysics(r, m, faceCount); }
            catch (Exception e) when (e is IOException || e is InvalidDataException) { DropPhysics(m, e.Message); }
            NotePhysics(m);
            return m;
        }
    }
}

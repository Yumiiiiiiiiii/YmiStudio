using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>コードから作る動作確認用の人型。配布物に第三者の素材を含めずに試せるようにする。</summary>
    public static class Mannequin
    {
        static readonly (HumanBodyBones bone, HumanBodyBones parent, float x, float y, float z, float thickness)[] Center =
        {
            (HumanBodyBones.Hips, HumanBodyBones.LastBone, 0, 0.75f, 0, 0.09f),
            (HumanBodyBones.Spine, HumanBodyBones.Hips, 0, 0.83f, 0, 0.07f),
            (HumanBodyBones.Chest, HumanBodyBones.Spine, 0, 0.92f, 0, 0.085f),
            (HumanBodyBones.UpperChest, HumanBodyBones.Chest, 0, 1.01f, 0, 0.09f),
            (HumanBodyBones.Neck, HumanBodyBones.UpperChest, 0, 1.11f, 0, 0.03f),
            (HumanBodyBones.Head, HumanBodyBones.Neck, 0, 1.17f, 0, 0.1f),
        };

        public static GameObject Create(string name = "YmiMannequin")
        {
            var root = new GameObject(name);
            var bones = new Dictionary<HumanBodyBones, Transform>();
            var thickness = new Dictionary<HumanBodyBones, float>();

            void Add(HumanBodyBones b, HumanBodyBones parent, Vector3 position, float t)
            {
                var go = new GameObject(b.ToString());
                go.transform.SetParent(parent == HumanBodyBones.LastBone ? root.transform : bones[parent], false);
                go.transform.position = position;
                bones[b] = go.transform;
                thickness[b] = t;
            }

            foreach (var c in Center) Add(c.bone, c.parent, new Vector3(c.x, c.y, c.z), c.thickness);
            foreach (var (side, s) in new[] { ("Left", -1f), ("Right", 1f) })   // +Z向きなので左は -X
            {
                HumanBodyBones B(string n) => (HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), side + n);
                Add(B("Shoulder"), HumanBodyBones.UpperChest, new Vector3(s * 0.035f, 1.07f, 0), 0.03f);
                Add(B("UpperArm"), B("Shoulder"), new Vector3(s * 0.12f, 1.07f, 0), 0.032f);
                Add(B("LowerArm"), B("UpperArm"), new Vector3(s * 0.31f, 1.07f, -0.005f), 0.027f);
                Add(B("Hand"), B("LowerArm"), new Vector3(s * 0.49f, 1.07f, 0), 0.028f);
                var z = new Dictionary<string, float> { { "Thumb", 0.03f }, { "Index", 0.022f }, { "Middle", 0.007f }, { "Ring", -0.008f }, { "Little", -0.022f } };
                foreach (var finger in z)
                {
                    var parent = B("Hand");
                    var i = 0;
                    foreach (var part in new[] { "Proximal", "Intermediate", "Distal" })
                    {
                        var bone = B(finger.Key + part);
                        var x = (finger.Key == "Thumb" ? 0.515f : 0.545f) + 0.022f * i++;
                        Add(bone, parent, new Vector3(s * x, 1.07f, finger.Value), 0.0065f);
                        parent = bone;
                    }
                }
                Add(B("UpperLeg"), HumanBodyBones.Hips, new Vector3(s * 0.07f, 0.73f, 0), 0.05f);
                Add(B("LowerLeg"), B("UpperLeg"), new Vector3(s * 0.07f, 0.405f, 0.006f), 0.04f);
                Add(B("Foot"), B("LowerLeg"), new Vector3(s * 0.07f, 0.07f, -0.008f), 0.033f);
                Add(B("Toes"), B("Foot"), new Vector3(s * 0.07f, 0.025f, 0.09f), 0.028f);
                Add(B("Eye"), HumanBodyBones.Head, new Vector3(s * 0.033f, 1.245f, 0.082f), 0.001f);
            }

            var builder = new MeshData(bones.Values.ToList());
            foreach (var kv in bones)
            {
                var b = kv.Key; var t = kv.Value;
                if (b == HumanBodyBones.Head) { builder.Ball(t, t.position + new Vector3(0, 0.08f, 0), new Vector3(0.1f, 0.105f, 0.095f), 0); continue; }
                if (b == HumanBodyBones.LeftEye || b == HumanBodyBones.RightEye) continue;
                var children = bones.Values.Where(c => c.parent == t && c.name != "LeftEye" && c.name != "RightEye").ToList();
                var to = children.Count > 0 ? children.Aggregate(Vector3.zero, (a, c) => a + c.position) / children.Count
                    : t.position + (t.position - t.parent.position).normalized * thickness[b] * 2.5f;
                if (b == HumanBodyBones.LeftHand || b == HumanBodyBones.RightHand) to = t.position + Vector3.right * Mathf.Sign(t.position.x) * 0.05f;
                builder.Ball(t, (t.position + to) * 0.5f, new Vector3(thickness[b], Vector3.Distance(t.position, to) * 0.5f + thickness[b] * 0.4f, thickness[b]), 1,
                    Quaternion.FromToRotation(Vector3.up, (to - t.position).normalized));
            }
            // 顔: 目と口。BlendShapeで閉じる・開くを確認できる
            var head = bones[HumanBodyBones.Head];
            var eyeStart = builder.vertices.Count;
            foreach (var s in new[] { -1f, 1f })
                builder.Ball(head, new Vector3(s * 0.033f, 1.245f, 0.089f), new Vector3(0.014f, 0.019f, 0.006f), 2);
            var mouthStart = builder.vertices.Count;
            builder.Ball(head, new Vector3(0, 1.195f, 0.087f), new Vector3(0.022f, 0.004f, 0.006f), 2);

            var mesh = builder.Build();
            mesh.name = name + "_mesh";
            Vector3[] Shape(int from, int to, System.Func<Vector3, Vector3> delta)
            {
                var d = new Vector3[mesh.vertexCount];
                for (int i = from; i < to; i++) d[i] = delta(builder.vertices[i]);
                return d;
            }
            var end = mesh.vertexCount;
            mesh.AddBlendShapeFrame("まばたき", 100, Shape(eyeStart, mouthStart, v => new Vector3(0, (1.245f - v.y) * 0.92f, 0)), null, null);
            mesh.AddBlendShapeFrame("笑い", 100, Shape(eyeStart, mouthStart, v => new Vector3(0, (1.245f - v.y) * 0.8f + 0.008f * (1 - Mathf.Abs(Mathf.Abs(v.x) - 0.033f) / 0.014f), 0)), null, null);
            mesh.AddBlendShapeFrame("あ", 100, Shape(mouthStart, end, v => new Vector3(-v.x * 0.35f, (v.y - 1.195f) * 4, 0)), null, null);
            mesh.AddBlendShapeFrame("mouth_smile", 100, Shape(mouthStart, end, v => new Vector3(v.x * 0.2f, Mathf.Abs(v.x) * 0.4f, 0)), null, null);

            var renderer = new GameObject("Body").AddComponent<SkinnedMeshRenderer>();
            renderer.transform.SetParent(root.transform, false);
            renderer.sharedMesh = mesh;
            renderer.bones = builder.bones.ToArray();
            renderer.rootBone = bones[HumanBodyBones.Hips];
            renderer.sharedMaterials = new[] { Material("skin", new Color(0.93f, 0.8f, 0.74f)), Material("suit", new Color(0.36f, 0.5f, 0.78f)), Material("face", new Color(0.12f, 0.1f, 0.16f)) };

            var description = new HumanDescription
            {
                human = bones.Select(kv => new HumanBone { boneName = kv.Value.name, humanName = HumanTrait.BoneName[(int)kv.Key], limit = new HumanLimit { useDefaultValues = true } }).ToArray(),
                skeleton = root.GetComponentsInChildren<Transform>().Select(t => new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale }).ToArray(),
                upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f, armStretch = 0.05f, legStretch = 0.05f,
            };
            var animator = root.AddComponent<Animator>();
            var avatar = AvatarBuilder.BuildHumanAvatar(root, description);
            avatar.name = name + "_avatar";
            animator.avatar = avatar;
            return root;
        }

        static Material Material(string name, Color color)
        {
            var shader = Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(shader) { name = name, color = color };
            m.SetFloat("_Glossiness", 0.15f);
            return m;
        }

        sealed class MeshData
        {
            public readonly List<Transform> bones;
            public readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<BoneWeight> weights = new List<BoneWeight>();
            readonly List<int>[] triangles = { new List<int>(), new List<int>(), new List<int>() };

            public MeshData(List<Transform> bones) => this.bones = bones;

            public void Ball(Transform bone, Vector3 center, Vector3 radius, int submesh, Quaternion? rotation = null)
            {
                const int Rings = 8, Sides = 12;
                var q = rotation ?? Quaternion.identity;
                var start = vertices.Count;
                var index = bones.IndexOf(bone);
                for (int r = 0; r <= Rings; r++)
                {
                    var v = Mathf.PI * r / Rings;
                    for (int s = 0; s <= Sides; s++)
                    {
                        var u = Mathf.PI * 2 * s / Sides;
                        var n = new Vector3(Mathf.Sin(v) * Mathf.Cos(u), Mathf.Cos(v), Mathf.Sin(v) * Mathf.Sin(u));
                        vertices.Add(center + q * Vector3.Scale(n, radius));
                        normals.Add(q * new Vector3(n.x / radius.x, n.y / radius.y, n.z / radius.z).normalized);
                        weights.Add(new BoneWeight { boneIndex0 = index, weight0 = 1 });
                    }
                }
                for (int r = 0; r < Rings; r++)
                    for (int s = 0; s < Sides; s++)
                    {
                        var a = start + r * (Sides + 1) + s;
                        var b = a + Sides + 1;
                        triangles[submesh].AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
                    }
            }

            public Mesh Build()
            {
                // メッシュはルート(原点)基準なので、bindposeはボーンの逆行列
                var mesh = new Mesh();
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.boneWeights = weights.ToArray();
                mesh.bindposes = bones.Select(b => b.worldToLocalMatrix).ToArray();
                mesh.subMeshCount = 3;
                for (int i = 0; i < 3; i++) mesh.SetTriangles(triangles[i], i);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        [MenuItem("Tools/Ymi Studio/確認用マネキンを作る")]
        static void CreateAsset()
        {
            var go = Create();
            const string folder = "Assets/YmiStudioSample";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "YmiStudioSample");
            var renderer = go.GetComponentInChildren<SkinnedMeshRenderer>();
            AssetDatabase.CreateAsset(renderer.sharedMesh, AssetDatabase.GenerateUniqueAssetPath(folder + "/mannequin_mesh.asset"));
            AssetDatabase.CreateAsset(go.GetComponent<Animator>().avatar, AssetDatabase.GenerateUniqueAssetPath(folder + "/mannequin_avatar.asset"));
            foreach (var m in renderer.sharedMaterials) AssetDatabase.CreateAsset(m, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + m.name + ".mat"));
            AssetDatabase.SaveAssets();
            Undo.RegisterCreatedObjectUndo(go, "Create mannequin");
            Selection.activeGameObject = go;
        }
    }
}

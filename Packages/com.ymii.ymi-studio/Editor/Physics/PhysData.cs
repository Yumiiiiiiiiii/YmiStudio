using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public sealed class PhysColliderData
    {
        public string id;
        public Transform root;
        public int shape;                 // 0:球 1:カプセル 2:平面
        public float radius, height;
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public bool inside;
    }

    /// <summary>VRCPhysBone 1つ分の読み取り結果。元のコンポーネントには書き込まない。</summary>
    public sealed class PhysChainData
    {
        public string id;
        public Transform root;
        public int category;
        public readonly List<Transform> bones = new List<Transform>();
        public readonly List<int> parents = new List<int>();
        public readonly List<float> ratios = new List<float>();     // 根元0 〜 毛先1
        public readonly List<Vector3> bindDirections = new List<Vector3>();
        public Vector3 endpoint;
        public int multiChild, limitType;
        public readonly Dictionary<string, float> values = new Dictionary<string, float>();
        public readonly Dictionary<string, AnimationCurve> curves = new Dictionary<string, AnimationCurve>();
        public readonly List<PhysColliderData> colliders = new List<PhysColliderData>();
        public readonly Dictionary<string, string> readOnly = new Dictionary<string, string>();
        public Vector3 limitRotation;
    }

    public static class PhysData
    {
        /// <summary>胸・頬などの体の揺れ。撮影用シミュレーションと風の対象から外す。</summary>
        public static bool IsSoftBody(PhysChainData c)
        {
            var n = c.root.name.ToLowerInvariant();
            return new[] { "breast", "cheek", "butt", "hip_", "upperleg", "thigh", "胸", "頬" }.Any(n.Contains);
        }

        /// <summary>分類ごとの風の受けやすさ(利用者の設定に掛ける)。</summary>
        public static float WindResponse(int category) =>
            category == 9 || category == 10 ? 0.35f : category >= 12 && category <= 14 ? 0.4f : category == 0 ? 0.6f : category == 15 ? 0.4f : 1f;

        public static readonly string[] Categories =
            { "前髪", "横髪", "後ろ髪", "ロングヘア", "ツインテール", "ポニーテール", "アホ毛", "ケモ耳", "尻尾", "スカート", "袖", "リボン", "ネックレス", "ピアス", "その他アクセサリー", "未分類" };

        /// <summary>撮影用シミュレーションが使う値。これ以外は参照のみ。</summary>
        public static readonly (string name, string label, float min, float max, float fallback, string help, string curve)[] Parameters =
        {
            ("pull", "Pull (戻る力)", 0, 1, 0.2f, "大きいほど元の形へ素早く戻ります。", "pullCurve"),
            ("spring", "Spring / Momentum (反動)", 0, 1, 0.2f, "大きいほど勢いが残り、よく揺れます。", "springCurve"),
            ("stiffness", "Stiffness (硬さ)", 0, 1, 0, "大きいほど元の角度から曲がりにくくなります。", "stiffnessCurve"),
            ("gravity", "Gravity (重力)", -1, 1, 0, "正で下へ垂れ、負で上へ浮きます。", "gravityCurve"),
            ("gravityFalloff", "Gravity Falloff", 0, 1, 0, "大きいほど、元の向きに近い状態では重力が弱まります。", "gravityFalloffCurve"),
            ("radius", "Radius (当たり判定)", 0, 0.5f, 0, "各ボーンの太さ。大きいほどコライダーから離れます。", "radiusCurve"),
            ("maxAngleX", "Max Angle (可動角)", 0, 180, 180, "元の向きから曲がれる最大角度(Limit Typeがある場合)。", "maxAngleXCurve"),
        };

        static readonly string[] ReadOnlyNames =
        {
            "version", "integrationType", "multiChildType", "immobileType", "immobile", "limitType", "maxAngleZ", "limitRotation",
            "allowCollision", "allowGrabbing", "allowPosing", "grabMovement", "snapToHand", "maxStretch", "maxSquish", "stretchMotion", "isAnimated", "parameter",
        };

        static object Get(object o, string name) =>
            o == null ? null : o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public)?.GetValue(o);

        static float Number(object o, string name, float fallback) => Get(o, name) is float f ? f : fallback;

        public static List<PhysChainData> Read(Transform avatar)
        {
            var list = new List<PhysChainData>();
            var components = avatar.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m != null && m.GetType().Name == "VRCPhysBone").ToList();
            var head = FindHead(avatar);
            bool Inside(Transform t) => t != null && (t == avatar || t.IsChildOf(avatar));
            foreach (var c in components)
            {
                var root = Get(c, "rootTransform") as Transform;
                if (root == null) root = c.transform;
                // 複製の外を指す参照は使わない
                if (!Inside(root)) continue;
                var chain = new PhysChainData { root = root };
                chain.id = PartNames.Path(root, avatar);
                if (list.Any(x => x.id == chain.id)) chain.id += "@" + list.Count;

                var ignore = new HashSet<Transform>();
                if (Get(c, "ignoreTransforms") is IEnumerable ignored)
                    foreach (var o in ignored) if (o is Transform t && t != null) ignore.Add(t);
                void Walk(Transform t, int parent, int depth)
                {
                    var index = chain.bones.Count;
                    chain.bones.Add(t);
                    chain.parents.Add(parent);
                    chain.ratios.Add(depth);
                    chain.bindDirections.Add(parent < 0 ? Vector3.zero : avatar.InverseTransformDirection(t.position - chain.bones[parent].position).normalized);
                    foreach (Transform child in t)
                        if (!ignore.Contains(child) && child.GetComponent<Renderer>() == null) Walk(child, index, depth + 1);
                }
                Walk(root, -1, 0);
                var deepest = Mathf.Max(1, chain.ratios.Max());
                for (int i = 0; i < chain.ratios.Count; i++) chain.ratios[i] /= deepest;

                chain.endpoint = Get(c, "endpointPosition") is Vector3 e ? e : Vector3.zero;
                chain.multiChild = Get(c, "multiChildType") is Enum mc ? Convert.ToInt32(mc) : 0;
                chain.limitType = Get(c, "limitType") is Enum lt ? Convert.ToInt32(lt) : 0;
                chain.limitRotation = Get(c, "limitRotation") is Vector3 lr ? lr : Vector3.zero;
                foreach (var p in Parameters)
                {
                    chain.values[p.name] = Number(c, p.name, p.fallback);
                    if (Get(c, p.curve) is AnimationCurve curve && curve.length > 0) chain.curves[p.curve] = new AnimationCurve(curve.keys);
                }
                foreach (var name in ReadOnlyNames)
                {
                    var v = Get(c, name);
                    if (v != null) chain.readOnly[name] = v.ToString();
                }
                if (Get(c, "colliders") is IEnumerable colliders)
                    foreach (var o in colliders)
                    {
                        if (!(o is MonoBehaviour col) || col == null || !Inside(col.transform)) continue;
                        var at = Get(col, "rootTransform") as Transform;
                        if (at == null) at = col.transform;
                        if (!Inside(at)) continue;
                        chain.colliders.Add(new PhysColliderData
                        {
                            id = PartNames.Path(col.transform, avatar), root = at,
                            shape = Get(col, "shapeType") is Enum st ? Convert.ToInt32(st) : 0,
                            radius = Number(col, "radius", 0.05f), height = Number(col, "height", 0),
                            position = Get(col, "position") is Vector3 cp ? cp : Vector3.zero,
                            rotation = Get(col, "rotation") is Quaternion q ? q : Quaternion.identity,
                            inside = Get(col, "insideBounds") is bool b && b,
                        });
                    }
                chain.category = Classify(chain, avatar, head);
                list.Add(chain);
            }
            return list;
        }

        static Transform FindHead(Transform avatar)
        {
            var animator = avatar.GetComponentInChildren<Animator>(true);
            if (animator != null && animator.avatar != null && animator.avatar.isHuman)
            {
                var human = animator.avatar.humanDescription.human.FirstOrDefault(h => h.humanName == "Head").boneName;
                var t = avatar.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == human);
                if (t != null) return t;
            }
            return avatar.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "Head");
        }

        static int Classify(PhysChainData chain, Transform avatar, Transform head)
        {
            var name = (chain.root.name + " " + (chain.root.parent != null ? chain.root.parent.name : "")).ToLowerInvariant();
            var own = chain.root.name.ToLowerInvariant();
            bool Has(params string[] keys) => keys.Any(own.Contains);
            if (Has("h_front")) return 0;
            if (Has("h_side")) return 1;
            if (Has("h_back")) return 2;
            if (Has("ribbon", "リボン", "strap", "string")) return 11;
            if (Has("twin")) return 4;
            if (Has("pony")) return 5;
            if (Has("ahoge", "アホ毛")) return 6;
            if (Has("kemo", "cat_ear", "catear", "animal_ear", "ear_")) return 7;
            if (Has("tail", "尻尾")) return 8;
            if (Has("skirt", "スカート", "weist", "waist", "west", "coat", "outer")) return 9;
            if (Has("sleeve", "袖")) return 10;
            if (Has("neck", "cross", "chain", "pendant")) return 12;
            if (Has("pierce", "earring")) return 13;
            var hair = name.Contains("hair") || name.Contains("髪");
            if (hair && Has("front", "bang")) return 0;
            if (hair && Has("side")) return 1;
            if (hair && Has("back", "rear")) return 2;
            if (hair && head != null && chain.bones.Count > 1)
            {
                // 名前で分からない髪は、頭から見た毛先の位置で分ける
                var tip = avatar.InverseTransformDirection(chain.bones[chain.bones.Count - 1].position - head.position);
                if (tip.y < -0.35f) return 3;
                if (tip.z > 0.04f) return Mathf.Abs(tip.x) > 0.07f ? 1 : 0;
                return Mathf.Abs(tip.x) > 0.08f ? 1 : 2;
            }
            if (Has("broach", "brooch", "acce", "boot", "wing", "konpeito", "beret")) return 14;
            return 15;
        }
    }
}

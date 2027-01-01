using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Animations;

namespace Ymi.PhotoStudio
{
    /// <summary>撮影用に複製したアバター。元のオブジェクトは読むだけで変更しない。</summary>
    public sealed class AvatarRig
    {
        public GameObject Source { get; private set; }
        public GameObject Root { get; private set; }
        public Animator Animator { get; private set; }
        public SkinnedMeshRenderer Face { get; private set; }
        public List<SkinnedMeshRenderer> Renderers { get; private set; }
        public AnimatorControllerSource Controllers { get; private set; }

        public float EyeHeight, Height, HeadUnit, ArmLength, LegLength, FootHeight;
        public Vector3 RootScale;
        public Quaternion HeadRest, LeftEyeRest, RightEyeRest;

        struct Pose { public Transform t; public Vector3 p; public Quaternion r; public Vector3 s; }
        readonly List<Pose> rest = new List<Pose>();
        readonly Dictionary<HumanBodyBones, Transform> bones = new Dictionary<HumanBodyBones, Transform>();
        readonly Dictionary<string, float> restShapes = new Dictionary<string, float>();

        public class AnimatorControllerSource { public List<RuntimeAnimatorController> All = new List<RuntimeAnimatorController>(); }

        public static string Validate(GameObject go)
        {
            if (go == null) return "アバターが選択されていません。";
            var a = go.GetComponent<Animator>();
            if (a == null) return "Animatorがありません。アバターのルートを指定してください。";
            if (a.avatar == null || !a.avatar.isHuman) return "Humanoidリグではありません。";
            return null;
        }

        public readonly Dictionary<Transform, Transform> Origin = new Dictionary<Transform, Transform>();
        public float Rest(SkinnedMeshRenderer r, int shape) => restShapes.TryGetValue(Key(r, r.sharedMesh.GetBlendShapeName(shape)), out var w) ? w : 0f;

        public static AvatarRig Create(Stage stage, GameObject source)
        {
            var error = Validate(source);
            if (error != null) throw new ArgumentException(error);

            var rig = new AvatarRig { Source = source, Controllers = new AnimatorControllerSource() };
            // 非アクティブな状態で複製し、複製側のコンポーネントのAwakeが走る前に除去する。
            var holder = stage.NewObject("actor");
            holder.SetActive(false);
            var clone = UnityEngine.Object.Instantiate(source, holder.transform);
            clone.name = source.name;
            {
                // 加工で名前や親子が変わる前に、元との対応を控える
                var from = source.GetComponentsInChildren<Transform>(true);
                var to = clone.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < from.Length && i < to.Length; i++) rig.Origin[to[i]] = from[i];
            }
            clone.transform.localPosition = Vector3.zero;
            clone.transform.localRotation = Quaternion.identity;
            rig.CollectControllers(clone);
            var gimmicks = FindGimmicks(clone);
            rig.Warnings = Inspect(clone);
            // 非表示・EditorOnlyの衣装は捨てずに「既定で非表示」として残し、衣装タブで着せられるようにする
            var off = clone.GetComponentsInChildren<Renderer>(true).Where(r => IsOff(r, clone.transform)).ToList();
            foreach (var t in clone.GetComponentsInChildren<Transform>(true))
                if (t != null && t != clone.transform && t.CompareTag("EditorOnly") && t.GetComponentsInChildren<Renderer>(true).Length == 0)
                    UnityEngine.Object.DestroyImmediate(t.gameObject);
            // 衣装の統合でボーンの親子が変わる前に、揺れ物の構成を読む
            rig.Physics = PhysData.Read(clone.transform);
            MergeOutfits(clone);
            rig.vrcConstraints = VrcConstraints.Read(clone.transform);
            StripScripts(clone);
            rig.TakeConstraints(clone);
            clone.SetActive(true);
            holder.SetActive(true);
            foreach (var t in holder.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.HideAndDontSave;
            rig.Root = holder;
            rig.Animator = clone.GetComponent<Animator>();
            rig.Animator.enabled = false;
            rig.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            rig.RootScale = clone.transform.localScale;
            rig.Init();
            foreach (var r in gimmicks) if (r != null) rig.HiddenByDefault.Add(r);
            foreach (var r in off)
            {
                if (r == null) continue;
                rig.HiddenByDefault.Add(r);
                r.enabled = false;
                for (var t = r.transform; t != null && t != clone.transform; t = t.parent) t.gameObject.SetActive(true);
            }
            return rig;
        }

        static bool IsOff(Renderer r, Transform root)
        {
            if (!r.enabled) return true;
            for (var t = r.transform; t != null && t != root; t = t.parent)
                if (!t.gameObject.activeSelf || t.CompareTag("EditorOnly")) return true;
            return false;
        }

        VrcConstraints vrcConstraints;

        public List<string> Warnings { get; private set; }

        // Unityの RotationConstraint(靴を足首に追従させる等)は手動の描画では評価されないので、自分で解く
        readonly List<RotationConstraint> constraints = new List<RotationConstraint>();

        void TakeConstraints(GameObject clone)
        {
            constraints.AddRange(clone.GetComponentsInChildren<RotationConstraint>(true).Where(c => c.constraintActive)
                .OrderBy(c => Depth(c.transform)));
            foreach (var c in constraints) c.constraintActive = false;
        }

        /// <summary>姿勢が決まった後に呼ぶ。元の回転から計算し直すので何度呼んでも同じ結果になる。</summary>
        public void ApplyConstraints()
        {
            vrcConstraints?.Apply();
            foreach (var c in constraints)
            {
                if (c == null) continue;
                Quaternion sum = default; float total = 0;
                for (int i = 0; i < c.sourceCount; i++)
                {
                    var source = c.GetSource(i);
                    if (source.sourceTransform == null || source.weight <= 0) continue;
                    total += source.weight;
                    sum = total == source.weight ? source.sourceTransform.rotation
                        : Quaternion.Slerp(sum, source.sourceTransform.rotation, source.weight / total);
                }
                if (total <= 0) continue;
                var t = c.transform;
                var parent = t.parent != null ? t.parent.rotation : Quaternion.identity;
                var local = Quaternion.Inverse(parent) * (sum * Quaternion.Euler(c.rotationOffset));
                var rest = c.rotationAtRest;
                var e = local.eulerAngles;
                if ((c.rotationAxis & Axis.X) == 0) e.x = rest.x;
                if ((c.rotationAxis & Axis.Y) == 0) e.y = rest.y;
                if ((c.rotationAxis & Axis.Z) == 0) e.z = rest.z;
                if (c.rotationAxis != (Axis.X | Axis.Y | Axis.Z)) local = Quaternion.Euler(e);
                t.localRotation = Quaternion.Slerp(Quaternion.Euler(rest), local, c.weight * Mathf.Clamp01(total));
            }
        }
        public List<PhysChainData> Physics { get; private set; }
        public HashSet<Renderer> HiddenByDefault { get; } = new HashSet<Renderer>();

        /// <summary>VRC Constraintで配置するアイテム(つかむ小物など)は位置を再現できないため既定で隠す。</summary>
        static List<Renderer> FindGimmicks(GameObject clone)
        {
            var list = new List<Renderer>();
            foreach (var r in clone.GetComponentsInChildren<Renderer>(true))
                for (var t = r.transform; t != null && t != clone.transform; t = t.parent)
                    if (t.GetComponents<MonoBehaviour>().Any(m => m != null && m.GetType().Name.StartsWith("VRC") && m.GetType().Name.EndsWith("Constraint")))
                    { list.Add(r); break; }
            return list;
        }

        /// <summary>撮影では再現できない仕組みを列挙する。</summary>
        static List<string> Inspect(GameObject clone)
        {
            var names = new HashSet<string>(clone.GetComponentsInChildren<MonoBehaviour>(true)
                .Where(m => m != null).Select(m => m.GetType().Name));
            var list = new List<string>();
            if (names.Contains("ModularAvatarScaleAdjuster")) list.Add("MA Scale Adjuster は反映されません。");
            if (names.Contains("ModularAvatarShapeChanger") || names.Contains("ModularAvatarObjectToggle"))
                list.Add("MAの Object Toggle / Shape Changer は反映されません。「MA反映」で反映した複製を作るか、衣装タブで表示を調整してください。");
            if (names.Any(n => n.StartsWith("VRC") && n.EndsWith("Constraint") && !VrcConstraints.Supported(n)))
                list.Add("VRC の Aim / LookAt / Scale Constraint はポーズに追従しません。");
            if (names.Any(VrcConstraints.Supported))
                list.Add("VRC の Position / Rotation / Parent Constraint は近似で追従します。");
            return list;
        }

        void CollectControllers(GameObject clone)
        {
            foreach (var mb in clone.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                var name = mb.GetType().Name;
                if (name == "VRCAvatarDescriptor")
                {
                    var layers = Field(mb, "baseAnimationLayers") as Array;
                    if (layers != null)
                        foreach (var l in layers)
                            AddController(l.GetType().GetField("animatorController")?.GetValue(l) as RuntimeAnimatorController);
                    var faceMesh = Field(mb, "VisemeSkinnedMesh") as SkinnedMeshRenderer;
                    // 複製の外を指す参照は使わない(ユーザーのメッシュを書き換えないため)
                    if (faceMesh != null && faceMesh.sharedMesh != null && faceMesh.transform.IsChildOf(clone.transform)) Face = faceMesh;
                }
                else if (name == "ModularAvatarMergeAnimator")
                    AddController(Field(mb, "animator") as RuntimeAnimatorController);
            }
        }

        void AddController(RuntimeAnimatorController c)
        {
            if (c != null && !Controllers.All.Contains(c)) Controllers.All.Add(c);
        }

        static object Field(object o, string name) =>
            o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(o);

        /// <summary>Modular AvatarのMergeArmature / BoneProxyを、複製上の付け替えで再現する。</summary>
        static void MergeOutfits(GameObject clone)
        {
            var behaviours = clone.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m != null).ToArray();
            var merges = behaviours.Where(m => m.GetType().Name == "ModularAvatarMergeArmature").ToList();
            // 浅い階層から順に統合する
            merges.Sort((a, b) => Depth(a.transform).CompareTo(Depth(b.transform)));
            foreach (var m in merges)
            {
                var reference = Field(m, "mergeTarget");
                if (reference == null) continue;
                var get = reference.GetType().GetMethod("Get", new[] { typeof(Component) });
                var target = get?.Invoke(reference, new object[] { m }) as GameObject;
                if (target == null) continue;
                var prefix = Field(m, "prefix") as string ?? "";
                var suffix = Field(m, "suffix") as string ?? "";
                Merge(m.transform, target.transform, prefix, suffix);
            }
            foreach (var m in behaviours.Where(m => m != null && m.GetType().Name == "ModularAvatarBoneProxy"))
            {
                var target = m.GetType().GetProperty("target")?.GetValue(m) as Transform;
                if (target == null || target == m.transform || target.IsChildOf(m.transform)) continue;
                var mode = Field(m, "attachmentMode")?.ToString() ?? "";
                m.transform.SetParent(target, true);
                if (mode.Contains("AtRoot") && !mode.Contains("KeepWorldPose")) m.transform.localPosition = Vector3.zero;
                if (mode == "AsChildAtRoot" || mode == "Unset") m.transform.localRotation = Quaternion.identity;
            }
        }

        static void Merge(Transform source, Transform target, string prefix, string suffix)
        {
            var children = new List<Transform>();
            foreach (Transform c in source) children.Add(c);
            foreach (var child in children)
            {
                var name = child.name;
                if (name.Length >= prefix.Length + suffix.Length && name.StartsWith(prefix) && name.EndsWith(suffix))
                    name = name.Substring(prefix.Length, name.Length - prefix.Length - suffix.Length);
                var match = target.Find(name);
                if (match != null && match != child) Merge(child, match, prefix, suffix);
            }
            // 対応ボーンの子にすることでスキニングが追従する
            source.SetParent(target, true);
        }

        static int Depth(Transform t)
        {
            int d = 0;
            while (t.parent != null) { d++; t = t.parent; }
            return d;
        }

        static void StripScripts(GameObject clone)
        {
            // RequireComponent の依存で消せないものがあるため複数回まわす
            for (int pass = 0; pass < 4; pass++)
                foreach (var mb in clone.GetComponentsInChildren<MonoBehaviour>(true))
                    if (mb != null && CanRemove(mb))
                        UnityEngine.Object.DestroyImmediate(mb);
            foreach (var c in clone.GetComponentsInChildren<Camera>(true)) c.enabled = false;
            foreach (var l in clone.GetComponentsInChildren<Light>(true)) l.enabled = false;
            foreach (var a in clone.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;
        }

        static bool CanRemove(MonoBehaviour mb)
        {
            var type = mb.GetType();
            foreach (var other in mb.GetComponents<MonoBehaviour>())
            {
                if (other == null || other == mb) continue;
                foreach (RequireComponent r in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                    if (Requires(r.m_Type0, type) || Requires(r.m_Type1, type) || Requires(r.m_Type2, type)) return false;
            }
            return true;
        }

        static bool Requires(Type required, Type actual) => required != null && required.IsAssignableFrom(actual);

        void Init()
        {
            foreach (var t in Root.GetComponentsInChildren<Transform>(true))
                rest.Add(new Pose { t = t, p = t.localPosition, r = t.localRotation, s = t.localScale });
            for (var b = HumanBodyBones.Hips; b < HumanBodyBones.LastBone; b++)
            {
                var t = Animator.GetBoneTransform(b);
                if (t != null) bones[b] = t;
            }
            Renderers = Root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh != null).ToList();
            foreach (var r in Renderers) { r.updateWhenOffscreen = true; r.forceMatrixRecalculationPerRender = true; }
            if (Face == null)
                Face = Renderers.OrderByDescending(r => r.sharedMesh.blendShapeCount).FirstOrDefault();
            foreach (var r in Renderers)
                for (int i = 0; i < r.sharedMesh.blendShapeCount; i++)
                    restShapes[Key(r, r.sharedMesh.GetBlendShapeName(i))] = r.GetBlendShapeWeight(i);
            HeadRest = Bone(HumanBodyBones.Head).rotation;
            var le = Bone(HumanBodyBones.LeftEye); var re = Bone(HumanBodyBones.RightEye);
            if (le != null) LeftEyeRest = le.rotation;
            if (re != null) RightEyeRest = re.rotation;
            Measure();
        }

        void Measure()
        {
            var head = Bone(HumanBodyBones.Head);
            var leftEye = Bone(HumanBodyBones.LeftEye);
            EyeHeight = leftEye != null ? leftEye.position.y : head.position.y + 0.05f;
            Height = EyeHeight * 1.11f;
            HeadUnit = Height * 0.14f;
            ArmLength = Distance(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm) +
                        Distance(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            LegLength = Distance(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg) +
                        Distance(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
            var foot = Bone(HumanBodyBones.RightFoot);
            FootHeight = foot != null ? Mathf.Max(0.02f, foot.position.y) : 0.08f;
        }

        float Distance(HumanBodyBones a, HumanBodyBones b)
        {
            var x = Bone(a); var y = Bone(b);
            return x != null && y != null ? Vector3.Distance(x.position, y.position) : 0.25f;
        }

        public Transform Bone(HumanBodyBones b) => bones.TryGetValue(b, out var t) ? t : null;

        Dictionary<Transform, Quaternion> restLocal;

        /// <summary>初期姿勢でのローカル回転。</summary>
        public Quaternion RestLocal(Transform t)
        {
            if (restLocal == null)
            {
                restLocal = new Dictionary<Transform, Quaternion>();
                foreach (var p in rest) if (p.t != null) restLocal[p.t] = p.r;
            }
            return restLocal.TryGetValue(t, out var r) ? r : t.localRotation;
        }

        public void ResetPose()
        {
            foreach (var p in rest)
            {
                if (p.t == null) continue;
                p.t.localPosition = p.p;
                p.t.localRotation = p.r;
                p.t.localScale = p.s;
            }
        }

        static string Key(SkinnedMeshRenderer r, string shape) => r.name + "/" + shape;

        public void ResetShapes()
        {
            foreach (var r in Renderers)
                for (int i = 0; i < r.sharedMesh.blendShapeCount; i++)
                    if (restShapes.TryGetValue(Key(r, r.sharedMesh.GetBlendShapeName(i)), out var w))
                        r.SetBlendShapeWeight(i, w);
        }

        public float RestShape(SkinnedMeshRenderer r, string shape) =>
            restShapes.TryGetValue(Key(r, shape), out var w) ? w : 0f;

        /// <summary>現在の姿勢の頂点(ワールド座標)。構図計算と接地に使う。</summary>
        public void CollectPoints(List<Vector3> points, Mesh scratch, int stride = 7)
        {
            var verts = new List<Vector3>();
            foreach (var r in Renderers)
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                r.BakeMesh(scratch, true);
                scratch.GetVertices(verts);
                var m = r.transform.localToWorldMatrix;
                // BakeMesh(useScale: true) はスケール適用済みなので回転と位置だけ掛ける
                m = Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one);
                for (int i = 0; i < verts.Count; i += stride) points.Add(m.MultiplyPoint3x4(verts[i]));
            }
        }
    }
}

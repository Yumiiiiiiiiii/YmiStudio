using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>
    /// 撮影専用の固定ステップVerletシミュレーション。VRChatのPhysBoneと同じ挙動ではない近似。
    /// 同じ姿勢・設定・フレーム数なら常に同じ結果になる。
    /// </summary>
    public static partial class PhysSim
    {
        public const int MaxFrame = 600;
        const float Dt = 1f / 60f;

        sealed class Node
        {
            public Transform t;
            public int parent;
            public float ratio, length, radius, pull, spring, stiffness, gravity, falloff, maxAngle;
            public Vector3 position, previous, localOffset, bindDirection;
            public Quaternion localRest, rotation;
            public Quaternion posed;             // 自分の子で曲げる前の回転。戻る向きの基準
            public bool tip;
            public readonly List<int> children = new List<int>();
        }

        sealed class Chain
        {
            public PhysChainData data;
            public ChainSet set;
            public int category;
            public Quaternion parentRotation;
            public readonly List<Node> nodes = new List<Node>();
            public readonly List<Shape> shapes = new List<Shape>();
        }

        public struct Shape { public int type; public Vector3 a, b; public float radius; public bool inside; public string id; }

        public static float Value(PhysChainData c, ChainSet set, string name, float ratio)
        {
            var p = PhysData.Parameters.First(x => x.name == name);
            var o = set?.values.FirstOrDefault(v => v.name == name);
            var value = o != null ? o.value : c.values.TryGetValue(name, out var v0) ? v0 : p.fallback;
            var curve = Curve(c, set, p.curve);
            return curve != null ? value * curve.Evaluate(ratio) : value;
        }

        public static AnimationCurve Curve(PhysChainData c, ChainSet set, string name)
        {
            var o = set?.curves.FirstOrDefault(v => v.name == name);
            if (o != null) return o.curve != null && o.curve.length > 0 ? o.curve : null;
            return c.curves.TryGetValue(name, out var curve) ? curve : null;
        }

        public static Shape Make(Transform root, int type, Vector3 position, Quaternion rotation, float radius, float height, bool inside, string id)
        {
            var scale = Mathf.Abs(root.lossyScale.x);
            var center = root.TransformPoint(position);
            var axis = root.rotation * rotation * Vector3.up;
            var half = Mathf.Max(0, height * scale * 0.5f - radius * scale);
            return type == 2
                ? new Shape { type = 2, a = center, b = axis, id = id }
                : new Shape { type = type, a = center - axis * (type == 1 ? half : 0), b = center + axis * (type == 1 ? half : 0), radius = radius * scale, inside = inside, id = id };
        }

        /// <summary>球の中心を形状の外(insideなら内)へ押し出す。押し出したら true。</summary>
        public static bool Push(Shape s, ref Vector3 p, float radius)
        {
            if (s.type == 2)
            {
                var depth = Vector3.Dot(p - s.a, s.b) - radius;
                if (depth >= 0) return false;
                p -= s.b * depth;
                return true;
            }
            var segment = s.b - s.a;
            var t = segment.sqrMagnitude > 1e-10f ? Mathf.Clamp01(Vector3.Dot(p - s.a, segment) / segment.sqrMagnitude) : 0;
            var closest = s.a + segment * t;
            var offset = p - closest;
            var distance = offset.magnitude;
            if (s.inside)
            {
                var limit = Mathf.Max(0, s.radius - radius);
                if (distance <= limit) return false;
                p = closest + offset / distance * limit;
                return true;
            }
            var min = s.radius + radius;
            if (distance >= min || distance < 1e-6f) return false;
            p = closest + offset / distance * min;
            return true;
        }

        public static ChainSet SetOf(PhysicsState state, string id) => state.chains.FirstOrDefault(c => c.id == id);

        /// <summary>姿勢を適用した直後のアバターに、揺れ物の結果を書き込む。</summary>
        public static void Apply(AvatarRig rig, PhysicsState state, WindState wind, IReadOnlyList<Shape> photoShapes) =>
            Apply(rig.Root.transform, rig.Physics, state, wind, photoShapes);

        public static void Apply(Transform avatar, IReadOnlyList<PhysChainData> physics, PhysicsState state, WindState wind, IReadOnlyList<Shape> photoShapes)
        {
            var chains = new List<Chain>();
            foreach (var data in physics)
            {
                if (data.root == null) continue;
                var set = SetOf(state, data.id);
                var mode = set?.mode ?? 0;
                if (mode == 2) { Restore(data, set); continue; }
                if (mode == 1 || !state.enabled || (PhysData.IsSoftBody(data) && !OptedIn(set))) continue;
                chains.Add(Build(avatar, data, set, state));
            }

            var frames = Mathf.Clamp(state.frame, 0, MaxFrame);
            for (int frame = 0; frame < frames; frame++)
                foreach (var chain in chains) Step(avatar, chain, state, wind, photoShapes, frame * Dt);
            foreach (var chain in chains) Write(chain);

            foreach (var data in physics)
            {
                var set = SetOf(state, data.id);
                if (set != null && set.bend != Vector3.zero) Bend(avatar, data, set.bend);
            }
        }

        /// <summary>胸・頬などは、利用者がその揺れ物を明示的に調整したときだけ動かす。</summary>
        static bool OptedIn(ChainSet set) => set != null && set.soft;

        static void Restore(PhysChainData data, ChainSet set)
        {
            var map = set.pose.ToDictionary(p => p.bone, p => p.rotation);
            foreach (var bone in data.bones)
                if (bone != null && map.TryGetValue(PartNames.Path(bone, data.root), out var r)) bone.localRotation = r;
        }

        public static List<BonePose> Snapshot(PhysChainData data) =>
            data.bones.Where(b => b != null).Select(b => new BonePose { bone = PartNames.Path(b, data.root), rotation = b.localRotation }).ToList();

        static void Bend(Transform avatar, PhysChainData data, Vector3 bend)
        {
            var frame = avatar.rotation;
            var deepest = Mathf.Max(1, Mathf.RoundToInt(data.bones.Count > 1 ? 1f / data.ratios.Where(r => r > 0).DefaultIfEmpty(1).Min() : 1));
            var step = Quaternion.Euler(bend.x / deepest, bend.z / deepest, bend.y / deepest);
            // 根元から順に同じ角度ずつ回すと、自然な弧になる
            foreach (var bone in data.bones)
                if (bone != null) bone.rotation = frame * step * Quaternion.Inverse(frame) * bone.rotation;
        }

        static Chain Build(Transform avatar, PhysChainData data, ChainSet set, PhysicsState state)
        {
            var chain = new Chain { data = data, set = set, category = set != null && set.category >= 0 ? set.category : data.category };
            var scale = Mathf.Abs(data.root.lossyScale.x);
            var map = new int[data.bones.Count];
            for (int i = 0; i < data.bones.Count; i++)
            {
                var t = data.bones[i];
                if (t == null) { map[i] = -1; continue; }
                var parent = data.parents[i] < 0 ? -1 : map[data.parents[i]];
                if (data.parents[i] >= 0 && parent < 0) { map[i] = -1; continue; }
                map[i] = chain.nodes.Count;
                Add(chain, state, new Node
                {
                    t = t, parent = parent, ratio = data.ratios[i], position = t.position, localRest = t.localRotation, rotation = t.rotation, posed = t.rotation,
                    localOffset = parent < 0 ? Vector3.zero : Quaternion.Inverse(chain.nodes[parent].t.rotation) * (t.position - chain.nodes[parent].position),
                    bindDirection = data.bindDirections[i],
                }, scale);
            }
            var leaves = chain.nodes.Where(n => n.children.Count == 0).ToList();
            foreach (var leaf in leaves)
            {
                if (data.endpoint == Vector3.zero) continue;
                var at = leaf.t.TransformPoint(data.endpoint);
                Add(chain, state, new Node
                {
                    tip = true, parent = chain.nodes.IndexOf(leaf), ratio = 1, position = at, rotation = leaf.t.rotation, posed = leaf.t.rotation,
                    localOffset = Quaternion.Inverse(leaf.t.rotation) * (at - leaf.position),
                    bindDirection = avatar.InverseTransformDirection(at - leaf.position).normalized,
                }, scale);
            }
            var disabled = state.disabledColliders;
            if (state.avatarColliders)
                foreach (var c in data.colliders)
                    if (c.root != null && !disabled.Contains(c.id))
                        chain.shapes.Add(Make(c.root, c.shape, c.position, c.rotation, c.radius, c.height, c.inside, c.id));
            return chain;
        }

        static void Add(Chain chain, PhysicsState state, Node n, float scale)
        {
            var d = chain.data;
            var set = chain.set;
            n.previous = n.position;
            n.length = n.localOffset.magnitude;
            n.radius = Value(d, set, "radius", n.ratio) * scale;
            n.pull = Value(d, set, "pull", n.ratio);
            n.spring = Value(d, set, "spring", n.ratio);
            n.stiffness = Value(d, set, "stiffness", n.ratio);
            n.gravity = Value(d, set, "gravity", n.ratio) * state.gravityScale;
            n.falloff = Value(d, set, "gravityFalloff", n.ratio);
            n.maxAngle = d.limitType == 0 ? 180 : Value(d, set, "maxAngleX", n.ratio);
            chain.nodes.Add(n);
            if (n.parent >= 0) chain.nodes[n.parent].children.Add(chain.nodes.Count - 1);
        }

        static void Step(Transform avatar, Chain chain, PhysicsState state, WindState wind, IReadOnlyList<Shape> photoShapes, float time)
        {
            var frame = avatar.rotation;
            var influence = (chain.set?.wind ?? 1f) * PhysData.WindResponse(chain.category);
            for (int i = 0; i < chain.nodes.Count; i++)
            {
                var n = chain.nodes[i];
                if (n.parent < 0) continue;
                var p = chain.nodes[n.parent];
                // 戻る向きは、親が自分の子に引かれて回る前の姿勢から求める(引かれた後を基準にすると戻らなくなる)
                var parentRotation = p.posed;
                var rest = (parentRotation * n.localOffset).normalized;
                var target = rest;
                if (n.gravity != 0)
                {
                    var bind = frame * n.bindDirection;
                    var strength = Mathf.Abs(n.gravity) * (1 - n.falloff * Mathf.Clamp01(Vector3.Dot(rest, bind)));
                    target = Vector3.Slerp(rest, n.gravity > 0 ? Vector3.down : Vector3.up, Mathf.Clamp01(strength));
                }
                var goal = p.position + target * n.length;

                var keep = Mathf.Clamp01(Mathf.Lerp(0.55f, 0.96f, n.spring) * (2 - Mathf.Clamp(state.damping, 0.1f, 1.9f)));
                var velocity = (n.position - n.previous) * Mathf.Min(keep, 0.98f);
                n.previous = n.position;
                var position = n.position + velocity + Wind.Acceleration(wind, n.position, time, chain.category, frame) * (influence * n.length * 0.06f);
                position += (goal - position) * Mathf.Clamp01(n.pull * 0.35f + n.stiffness * 0.2f + 0.02f);

                var direction = (position - p.position).normalized;
                var limit = Mathf.Min(n.maxAngle, Mathf.Lerp(180, 8, n.stiffness));
                var angle = Vector3.Angle(target, direction);
                if (angle > limit) direction = Vector3.Slerp(target, direction, limit / angle);
                position = p.position + direction * n.length;

                foreach (var s in chain.shapes) Push(s, ref position, n.radius);
                foreach (var s in photoShapes) Push(s, ref position, n.radius);
                direction = (position - p.position).normalized;
                n.position = p.position + direction * n.length;
                n.posed = n.tip ? parentRotation : Quaternion.FromToRotation(rest, direction) * parentRotation * n.localRest;
                n.rotation = n.posed;
                Orient(chain, n.parent);
            }
        }

        /// <summary>子の向きから親ボーンの回転を求める。</summary>
        static void Orient(Chain chain, int index)
        {
            var n = chain.nodes[index];
            var upper = n.posed;
            if (n.children.Count > 1 && chain.data.multiChild == 0) { n.rotation = upper; return; }
            var rest = Vector3.zero; var actual = Vector3.zero;
            var count = chain.data.multiChild == 1 ? 1 : n.children.Count;
            for (int k = 0; k < count; k++)
            {
                var child = chain.nodes[n.children[k]];
                rest += (upper * child.localOffset).normalized;
                actual += (child.position - n.position).normalized;
            }
            n.rotation = Quaternion.FromToRotation(rest.normalized, actual.normalized) * upper;
        }

        static void Write(Chain chain)
        {
            foreach (var n in chain.nodes)
                if (!n.tip) n.t.rotation = n.rotation;
        }
    }
}

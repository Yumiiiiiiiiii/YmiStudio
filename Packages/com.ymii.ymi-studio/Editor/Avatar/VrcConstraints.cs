using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>
    /// VRC Constraint(Position / Rotation / Parent)を撮影の複製で解く近似。VRC SDK を参照せずに読む。
    /// Aim / LookAt / Scale、FreezeToWorld、なめらか追従は扱わない。
    /// </summary>
    public sealed class VrcConstraints
    {
        struct Source { public Transform transform; public float weight; public Vector3 position, rotation; }
        sealed class Item
        {
            public Transform target;
            public bool position, rotation, parent, local;
            public float weight;
            public Vector3 positionOffset, rotationOffset, positionRest, rotationRest;
            public bool[] move = { true, true, true }, turn = { true, true, true };
            public List<Source> sources = new List<Source>();
        }

        readonly List<Item> items = new List<Item>();
        public int Count => items.Count;

        static object Get(object o, string name)
        {
            for (var type = o.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null) return field.GetValue(o);
            }
            return null;
        }

        static T Value<T>(object o, string name, T fallback = default) => Get(o, name) is T v ? v : fallback;

        public static bool Supported(string typeName) =>
            typeName == "VRCPositionConstraint" || typeName == "VRCRotationConstraint" || typeName == "VRCParentConstraint";

        /// <summary>コンポーネントを取り除く前に呼ぶ。root の外を動かす指定は、元を書き換えないように無視する。</summary>
        public static VrcConstraints Read(Transform root) => Read(root, root.GetComponentsInChildren<MonoBehaviour>(true)
            .Where(m => m != null).Select(m => ((object)m, m.transform)));

        /// <summary>部品と、それが付いている Transform の組から読む。</summary>
        public static VrcConstraints Read(Transform root, IEnumerable<(object component, Transform self)> components)
        {
            var result = new VrcConstraints();
            foreach (var (m, self) in components)
            {
                var type = m.GetType().Name;
                if (!Supported(type) || !Value(m, "IsActive", false)) continue;
                var target = Value<Transform>(m, "TargetTransform");
                if (target == null) target = self;
                if (!target.IsChildOf(root) || !(Get(m, "Sources") is IEnumerable sources)) continue;
                if (m is Behaviour behaviour && !behaviour.enabled || Value(m, "FreezeToWorld", false)) continue;
                if (!Working(root, self, target)) continue;
                var item = new Item
                {
                    target = target, weight = Value(m, "GlobalWeight", 1f), local = Value(m, "SolveInLocalSpace", false),
                    parent = type == "VRCParentConstraint", position = type != "VRCRotationConstraint", rotation = type != "VRCPositionConstraint",
                    positionOffset = Value(m, "PositionOffset", Vector3.zero), rotationOffset = Value(m, "RotationOffset", Vector3.zero),
                    positionRest = Value(m, "PositionAtRest", target.localPosition), rotationRest = Value(m, "RotationAtRest", target.localEulerAngles),
                    move = new[] { Value(m, "AffectsPositionX", true), Value(m, "AffectsPositionY", true), Value(m, "AffectsPositionZ", true) },
                    turn = new[] { Value(m, "AffectsRotationX", true), Value(m, "AffectsRotationY", true), Value(m, "AffectsRotationZ", true) },
                };
                foreach (var s in sources)
                {
                    var from = Value<Transform>(s, "SourceTransform");
                    var weight = Value(s, "Weight", 0f);
                    if (from == null || weight <= 0) continue;
                    item.sources.Add(new Source { transform = from, weight = weight, position = Value(s, "ParentPositionOffset", Vector3.zero), rotation = Value(s, "ParentRotationOffset", Vector3.zero) });
                }
                if (item.sources.Count > 0 && item.weight > 0) result.items.Add(item);
            }
            result.items.Sort((a, b) => Depth(a.target).CompareTo(Depth(b.target)));
            return result;
        }

        /// <summary>
        /// 非表示のオブジェクトに付いた部品は動かさない。ただし衣装のように、まとめて非表示の中だけを動かすものは残す
        /// (衣装タブで表示したときに効くように)。
        /// </summary>
        static bool Working(Transform root, Transform self, Transform target)
        {
            Transform off = null;
            for (var t = self; t != null && t != root; t = t.parent)
                if (!t.gameObject.activeSelf) off = t;
            return off == null || target.IsChildOf(off);
        }

        static int Depth(Transform t) { var d = 0; for (; t != null; t = t.parent) d++; return d; }

        /// <summary>姿勢が決まった後に呼ぶ。休めの値から計算し直すので、何度呼んでも同じ結果になる。</summary>
        public void Apply()
        {
            foreach (var item in items)
            {
                var t = item.target;
                if (t == null) continue;
                var position = Vector3.zero;
                var rotation = Quaternion.identity;
                float total = 0;
                foreach (var s in item.sources)
                {
                    if (s.transform == null) continue;
                    var p = item.parent ? s.transform.position + s.transform.rotation * s.position
                        : item.local ? s.transform.localPosition : s.transform.position;
                    var q = item.parent ? s.transform.rotation * Quaternion.Euler(s.rotation)
                        : item.local ? s.transform.localRotation : s.transform.rotation;
                    total += s.weight;
                    position += (p - position) * (s.weight / total);
                    rotation = Quaternion.Slerp(rotation, q, s.weight / total);
                }
                if (total <= 0) continue;
                var blend = Mathf.Clamp01(item.weight) * Mathf.Clamp01(total);
                var up = t.parent;
                if (item.position)
                {
                    var solved = item.parent ? position : position + item.positionOffset;
                    if ((item.parent || !item.local) && up != null) solved = up.InverseTransformPoint(solved);
                    for (int i = 0; i < 3; i++) if (!item.move[i]) solved[i] = item.positionRest[i];
                    t.localPosition = Vector3.Lerp(item.positionRest, solved, blend);
                }
                if (item.rotation)
                {
                    var solved = item.parent ? rotation : rotation * Quaternion.Euler(item.rotationOffset);
                    if ((item.parent || !item.local) && up != null) solved = Quaternion.Inverse(up.rotation) * solved;
                    if (!item.turn.All(x => x))
                    {
                        var e = solved.eulerAngles;
                        for (int i = 0; i < 3; i++) if (!item.turn[i]) e[i] = item.rotationRest[i];
                        solved = Quaternion.Euler(e);
                    }
                    t.localRotation = Quaternion.Slerp(Quaternion.Euler(item.rotationRest), solved, blend);
                }
            }
        }
    }
}

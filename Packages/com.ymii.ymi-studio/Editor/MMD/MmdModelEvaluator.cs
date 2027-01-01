using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>
    /// PMX の設定(変形階層・付与・IK)に従う評価。公開されている互換実装 saba の手順に合わせている。
    /// MMD 本体との一致は未確認。物理演算は行わないので「物理後変形」は順番だけを反映する。
    /// </summary>
    public sealed partial class MmdPose
    {
        void EvaluateModel(Vector3[] animPosition, Quaternion[] animRotation, System.Func<int, bool> ikEnabled)
        {
            var bones = skeleton.bones;
            var n = bones.Count;
            var ik = Enumerable.Repeat(Quaternion.identity, n).ToArray();
            var append = Enumerable.Repeat(Quaternion.identity, n).ToArray();
            var appendMove = new Vector3[n];

            var children = new List<int>[n];
            for (int i = 0; i < n; i++) children[i] = new List<int>();
            var roots = new List<int>();
            for (int i = 0; i < n; i++)
                if (bones[i].parent >= 0) children[bones[i].parent].Add(i); else roots.Add(i);

            void Update(int i)
            {
                var b = bones[i];
                var local = ik[i] * animRotation[i] * append[i];
                var move = animPosition[i] + appendMove[i];
                if (b.parent >= 0)
                {
                    rotation[i] = rotation[b.parent] * local;
                    position[i] = position[b.parent] + rotation[b.parent] * (b.rest - bones[b.parent].rest + move);
                }
                else
                {
                    rotation[i] = local;
                    position[i] = b.rest + move;
                }
                foreach (var c in children[i]) Update(c);
            }
            foreach (var r in roots) Update(r);

            // OrderBy は安定なので、同じ階層では番号順のまま
            foreach (var i in Enumerable.Range(0, n).OrderBy(i => bones[i].afterPhysics).ThenBy(i => bones[i].layer))
            {
                var b = bones[i];
                if (b.append >= 0 && (b.appendRotate || b.appendMove))
                {
                    var s = b.append;
                    var chained = !b.localAppend && bones[s].append >= 0;
                    if (b.appendRotate)
                        append[i] = Quaternion.SlerpUnclamped(Quaternion.identity, ik[s] * (chained && bones[s].appendRotate ? append[s] : animRotation[s]), b.appendRatio);
                    if (b.appendMove)
                        appendMove[i] = (chained && bones[s].appendMove ? appendMove[s] : animPosition[s]) * b.appendRatio;
                    Update(i);
                }
                if (b.ik != null && ikEnabled(i)) Solve(i, b.ik, ik, animRotation, append, Update);
            }
        }

        void Solve(int goal, MmdSkeleton.Ik chain, Quaternion[] ik, Quaternion[] anim, Quaternion[] append, System.Action<int> update)
        {
            var effector = chain.target;
            var best = float.MaxValue;
            var saved = new Quaternion[chain.links.Length];
            for (int k = 0; k < chain.links.Length; k++) { ik[chain.links[k].bone] = Quaternion.identity; saved[k] = Quaternion.identity; }
            foreach (var link in chain.links.Reverse()) update(link.bone);

            for (int iteration = 0; iteration < chain.iterations; iteration++)
            {
                foreach (var link in chain.links)
                {
                    var i = link.bone;
                    if (i == effector) continue;
                    var inverse = Quaternion.Inverse(rotation[i]);
                    var from = (inverse * (position[effector] - position[i])).normalized;
                    var to = (inverse * (position[goal] - position[i])).normalized;
                    var angle = Mathf.Acos(Mathf.Clamp(Vector3.Dot(from, to), -1, 1));
                    if (angle < 1e-5f) continue;
                    angle = Mathf.Min(angle, chain.limit);
                    var axis = Vector3.Cross(from, to);
                    // 真っ直ぐで回す向きが決まらないときは、曲げられる軸を使う
                    if (axis.sqrMagnitude < 1e-12f) axis = Vector3.right;
                    var total = ik[i] * anim[i] * append[i] * Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis.normalized);
                    if (link.limited) total = Limit(link, total, ik[i] * anim[i] * append[i], angle, axis, iteration < chain.iterations / 2);
                    ik[i] = total * Quaternion.Inverse(anim[i] * append[i]);
                    update(i);
                }
                var distance = (position[goal] - position[effector]).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    for (int k = 0; k < saved.Length; k++) saved[k] = ik[chain.links[k].bone];
                }
                else
                {
                    for (int k = 0; k < saved.Length; k++) ik[chain.links[k].bone] = saved[k];
                    foreach (var link in chain.links.Reverse()) update(link.bone);
                    break;
                }
            }
        }

        /// <summary>角度制限。制限は MMD の座標のまま(ラジアン)。1軸だけの関節(ひざ)は、その軸の回転として扱う。</summary>
        static Quaternion Limit(MmdSkeleton.Link link, Quaternion total, Quaternion before, float step, Vector3 stepAxis, bool reflect)
        {
            var free = -1;
            var count = 0;
            for (int a = 0; a < 3; a++) if (link.min[a] != 0 || link.max[a] != 0) { free = a; count++; }
            if (count == 0) return Quaternion.identity;
            if (count == 1)
            {
                var axis = Vector3.zero;
                axis[free] = 1;
                var current = 2 * Mathf.Atan2(Vector3.Dot(new Vector3(before.x, before.y, before.z), axis), before.w);
                if (current > Mathf.PI) current -= 2 * Mathf.PI;
                if (current < -Mathf.PI) current += 2 * Mathf.PI;
                var next = current + (Vector3.Dot(stepAxis, axis) < 0 ? -step : step);
                // 反復の前半は、制限の反対側へ向かった分を折り返して曲がる向きを見つける
                if (reflect && (next < link.min[free] || next > link.max[free]) && -next >= link.min[free] && -next <= link.max[free]) next = -next;
                return Quaternion.AngleAxis(Mathf.Clamp(next, link.min[free], link.max[free]) * Mathf.Rad2Deg, axis);
            }
            // R = Rx * Ry * Rz として分解する
            var m = Matrix4x4.Rotate(total);
            var y = Mathf.Asin(Mathf.Clamp(m.m02, -1, 1));
            var x = Mathf.Atan2(-m.m12, m.m22);
            var z = Mathf.Atan2(-m.m01, m.m00);
            x = Mathf.Clamp(x, link.min.x, link.max.x);
            y = Mathf.Clamp(y, link.min.y, link.max.y);
            z = Mathf.Clamp(z, link.min.z, link.max.z);
            return Quaternion.AngleAxis(x * Mathf.Rad2Deg, Vector3.right) * Quaternion.AngleAxis(y * Mathf.Rad2Deg, Vector3.up)
                * Quaternion.AngleAxis(z * Mathf.Rad2Deg, Vector3.forward);
        }
    }
}

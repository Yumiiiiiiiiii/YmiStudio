using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>変形の途中(物理後ボーンの前)で、ボーンの姿勢を外から決める。</summary>
    public interface IBoneDriver
    {
        /// <summary>set(ボーン, 基準姿勢からの回転, 位置)。位置が null なら親から決まる位置のまま。親を先に渡すこと。</summary>
        void Drive(MmdPose pose, Action<int, Quaternion, Vector3?> set);
    }

    /// <summary>
    /// PMX の設定(変形階層・付与・IK)に従う評価。PMX の各項目の意味と一般的な幾何学から書いている。
    /// IK は、ひざ型(1軸の関節＋自由な関節)は余弦定理で直接解き、それ以外は CCD で解く。
    /// 以前の版は公開実装 saba の手順に合わせていた(作者は MIT の実装を読んだことがある)。MMD 本体との一致は未確認。
    /// </summary>
    public sealed partial class MmdPose
    {
        void EvaluateModel(Vector3[] animPosition, Quaternion[] animRotation, Func<int, bool> ikEnabled, IBoneDriver driver = null)
        {
            var bones = skeleton.bones;
            var n = bones.Count;
            var solved = Enumerable.Repeat(Quaternion.identity, n).ToArray();   // IK が加える回転
            var granted = Enumerable.Repeat(Quaternion.identity, n).ToArray();  // 付与された回転
            var grantedMove = new Vector3[n];
            var driven = new (bool on, Quaternion local, Vector3? move)[n];

            var children = new List<int>[n];
            for (int i = 0; i < n; i++) children[i] = new List<int>();
            var roots = new List<int>();
            for (int i = 0; i < n; i++)
                if (bones[i].parent >= 0) children[bones[i].parent].Add(i); else roots.Add(i);

            Quaternion Local(int i) => driven[i].on ? driven[i].local : solved[i] * animRotation[i] * granted[i];

            void Refresh(int i)
            {
                var b = bones[i];
                var p = b.parent;
                var parentTurn = p >= 0 ? rotation[p] : Quaternion.identity;
                var from = p >= 0 ? position[p] : Vector3.zero;
                var offset = (p >= 0 ? b.rest - bones[p].rest : b.rest) + animPosition[i] + grantedMove[i];
                rotation[i] = parentTurn * Local(i);
                position[i] = driven[i].on && driven[i].move.HasValue ? driven[i].move.Value : from + parentTurn * offset;
                foreach (var c in children[i]) Refresh(c);
            }

            void Apply(int i)
            {
                var b = bones[i];
                if (b.append >= 0 && (b.appendRotate || b.appendMove))
                {
                    // 付与元がさらに付与を受けている場合は、その結果を受け継ぐ(ローカル付与を除く)
                    var s = b.append;
                    var inherits = !b.localAppend && bones[s].append >= 0;
                    if (b.appendRotate)
                    {
                        var source = driven[s].on ? driven[s].local
                            : solved[s] * (inherits && bones[s].appendRotate ? granted[s] : animRotation[s]);
                        granted[i] = Quaternion.SlerpUnclamped(Quaternion.identity, source, b.appendRatio);
                    }
                    if (b.appendMove)
                        grantedMove[i] = (inherits && bones[s].appendMove ? grantedMove[s] : animPosition[s]) * b.appendRatio;
                    Refresh(i);
                }
                if (b.ik == null || !ikEnabled(i)) return;

                // IK の目標回転を作る: ここで local を回し、solved に差分として残す
                void Turn(int bone, Quaternion local)
                {
                    solved[bone] = local * Quaternion.Inverse(animRotation[bone] * granted[bone]);
                    Refresh(bone);
                }
                foreach (var link in b.ik.links) solved[link.bone] = Quaternion.identity;
                Refresh(b.ik.links[b.ik.links.Length - 1].bone);
                if (!SolveHinge(i, b.ik, Turn)) SolveChain(i, b.ik, Local, Turn);
            }

            void Run(bool after)
            {
                // OrderBy は安定なので、同じ階層では番号順のまま
                foreach (var i in Enumerable.Range(0, n).Where(i => bones[i].afterPhysics == after).OrderBy(i => bones[i].layer)) Apply(i);
            }

            foreach (var r in roots) Refresh(r);
            Run(false);
            driver?.Drive(this, (bone, turn, place) =>
            {
                var p = bones[bone].parent;
                driven[bone] = (true, (p >= 0 ? Quaternion.Inverse(rotation[p]) : Quaternion.identity) * turn, place);
                Refresh(bone);
            });
            Run(true);
        }

        static int SingleAxis(MmdSkeleton.Link link)
        {
            var axis = -1;
            for (int a = 0; a < 3; a++)
                if (link.min[a] != 0 || link.max[a] != 0) { if (axis >= 0) return -1; axis = a; }
            return axis;
        }

        /// <summary>
        /// ひざ型: 先端の関節は1軸で曲がり、根元は自由。根元から目標までの距離になる曲げ角を余弦定理で求め、
        /// 次に根元を回して先端を目標の方向へ向ける。根元のねじりはモーションのまま残る。
        /// </summary>
        bool SolveHinge(int goal, MmdSkeleton.Ik chain, Action<int, Quaternion> turn)
        {
            if (chain.links.Length != 2) return false;
            var knee = chain.links[0];
            var root = chain.links[1];
            var index = knee.limited ? SingleAxis(knee) : -1;
            if (index < 0 || root.limited || skeleton.bones[knee.bone].parent != root.bone) return false;
            var axis = Vector3.zero;
            axis[index] = 1;

            turn(knee.bone, Quaternion.identity);
            var upper = Quaternion.Inverse(rotation[root.bone]) * (position[knee.bone] - position[root.bone]);
            var lower = Quaternion.Inverse(rotation[knee.bone]) * (position[chain.target] - position[knee.bone]);
            var reach = Vector3.Distance(position[goal], position[root.bone]);

            // |upper + R(θ)·lower|² = reach² を解く。upper·R(θ)lower = fixed + p cosθ + q sinθ
            var along = Vector3.Dot(upper, axis) * Vector3.Dot(lower, axis);
            var p = Vector3.Dot(upper, lower) - along;
            var q = Vector3.Dot(upper, Vector3.Cross(axis, lower));
            var size = Mathf.Sqrt(p * p + q * q);
            if (size < 1e-8f) return false;
            var wanted = (reach * reach - upper.sqrMagnitude - lower.sqrMagnitude) * 0.5f;
            var middle = Mathf.Atan2(q, p);
            var spread = Mathf.Acos(Mathf.Clamp((wanted - along) / size, -1, 1));

            float lo = knee.min[index], hi = knee.max[index];
            float Outside(float a) => Mathf.Max(lo - a, a - hi, 0);
            float Wrap(float a) => Mathf.Repeat(a + Mathf.PI, 2 * Mathf.PI) - Mathf.PI;
            float a1 = Wrap(middle + spread), a2 = Wrap(middle - spread), centre = (lo + hi) * 0.5f;
            // 制限の内側にある解を使う。両方とも内側なら、制限の中央に近いほう
            var difference = Outside(a1) - Outside(a2);
            var angle = Mathf.Abs(difference) > 1e-5f ? (difference < 0 ? a1 : a2)
                : Mathf.Abs(a1 - centre) <= Mathf.Abs(a2 - centre) ? a1 : a2;
            turn(knee.bone, Quaternion.AngleAxis(Mathf.Clamp(angle, lo, hi) * Mathf.Rad2Deg, axis));

            var aim = Quaternion.FromToRotation(position[chain.target] - position[root.bone], position[goal] - position[root.bone]);
            var parent = skeleton.bones[root.bone].parent;
            var parentTurn = parent >= 0 ? rotation[parent] : Quaternion.identity;
            turn(root.bone, Quaternion.Inverse(parentTurn) * aim * rotation[root.bone]);
            return true;
        }

        /// <summary>CCD: 関節を先端側から順に、先端が目標の方向を向くように少しずつ回す。</summary>
        void SolveChain(int goal, MmdSkeleton.Ik chain, Func<int, Quaternion> local, Action<int, Quaternion> turn)
        {
            for (int pass = 0; pass < chain.iterations; pass++)
            {
                if ((position[goal] - position[chain.target]).sqrMagnitude < 1e-6f) return;
                foreach (var link in chain.links)
                {
                    var i = link.bone;
                    if (i == chain.target) continue;
                    var aim = Quaternion.FromToRotation(position[chain.target] - position[i], position[goal] - position[i]);
                    aim = Quaternion.RotateTowards(Quaternion.identity, aim, chain.limit * Mathf.Rad2Deg);
                    var parent = skeleton.bones[i].parent;
                    var parentTurn = parent >= 0 ? rotation[parent] : Quaternion.identity;
                    var next = Quaternion.Inverse(parentTurn) * aim * rotation[i];
                    turn(i, link.limited ? Within(link, next) : next);
                }
            }
        }

        /// <summary>回転を各軸の制限(ラジアン、MMD の座標)の中に収める。1軸の関節は、その軸まわりの成分だけを残す。</summary>
        static Quaternion Within(MmdSkeleton.Link link, Quaternion q)
        {
            var index = SingleAxis(link);
            if (index >= 0)
            {
                if (q.w < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                var axis = Vector3.zero;
                axis[index] = 1;
                var twist = 2 * Mathf.Atan2(index == 0 ? q.x : index == 1 ? q.y : q.z, q.w);
                return Quaternion.AngleAxis(Mathf.Clamp(twist, link.min[index], link.max[index]) * Mathf.Rad2Deg, axis);
            }
            var e = q.eulerAngles;
            for (int a = 0; a < 3; a++) e[a] = Mathf.Clamp(Mathf.DeltaAngle(0, e[a]), link.min[a] * Mathf.Rad2Deg, link.max[a] * Mathf.Rad2Deg);
            return Quaternion.Euler(e);
        }
    }
}

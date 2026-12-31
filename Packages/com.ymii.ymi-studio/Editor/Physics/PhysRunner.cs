using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public static partial class PhysSim
    {
        /// <summary>
        /// 動画用。固定60Hzで1tickずつ進める。持ち越すのは粒子の position / previous だけで、
        /// 根元・初期向き・当たり判定は毎回その時刻の姿勢から作り直す。
        /// </summary>
        public sealed class Runner
        {
            public const float Rate = 60f;
            const float Jump = 0.3f;    // 1tickでこれ以上根元が動いたら瞬間移動とみなす(m)
            readonly Dictionary<(Transform, bool), (Vector3 position, Vector3 previous)> particles =
                new Dictionary<(Transform, bool), (Vector3, Vector3)>();
            readonly Dictionary<Transform, Vector3> roots = new Dictionary<Transform, Vector3>();

            /// <summary>回転を焼き込む対象のボーン(順序は固定)。</summary>
            public static List<Transform> Bones(IReadOnlyList<PhysChainData> physics) =>
                physics.Where(d => d.root != null).SelectMany(d => d.bones).Where(b => b != null).Distinct().ToList();

            /// <summary>姿勢を適用した直後に呼ぶ。</summary>
            public void Step(Transform avatar, IReadOnlyList<PhysChainData> physics, PhysicsState state, WindState wind,
                IReadOnlyList<Shape> photoShapes, float time)
            {
                foreach (var data in physics)
                {
                    if (data.root == null) continue;
                    var set = SetOf(state, data.id);
                    var mode = set?.mode ?? 0;
                    if (mode == 2) { Restore(data, set); continue; }
                    if (mode == 1 || !state.enabled || (PhysData.IsSoftBody(data) && !OptedIn(set))) continue;
                    var chain = Build(avatar, data, set, state);
                    var shift = Vector3.zero;
                    if (roots.TryGetValue(data.root, out var last) && (data.root.position - last).magnitude > Jump) shift = data.root.position - last;
                    roots[data.root] = data.root.position;
                    foreach (var n in chain.nodes)
                    {
                        if (n.parent < 0) continue;
                        if (particles.TryGetValue(Key(chain, n), out var p)) { n.position = p.position + shift; n.previous = p.previous + shift; }
                    }
                    PhysSim.Step(avatar, chain, state, wind, photoShapes, time);
                    foreach (var n in chain.nodes)
                        if (n.parent >= 0) particles[Key(chain, n)] = (n.position, n.previous);
                    Write(chain);
                }
                foreach (var data in physics)
                {
                    var set = SetOf(state, data.id);
                    if (set != null && set.bend != Vector3.zero) Bend(avatar, data, set.bend);
                }
            }

            static (Transform, bool) Key(Chain chain, Node n) => n.tip ? (chain.nodes[n.parent].t, true) : (n.t, false);
        }
    }
}

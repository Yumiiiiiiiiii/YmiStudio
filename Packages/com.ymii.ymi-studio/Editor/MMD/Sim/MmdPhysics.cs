using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>
    /// PMX/PMD の剛体をボーンへ結び付け、60Hz の固定間隔で先頭から順に計算する。
    /// 結果を間隔ごとに覚えるので、どの順でフレームを指定しても同じ姿勢になる(同じ環境の場合)。
    /// </summary>
    public sealed class MmdPhysics
    {
        public const int TicksPerFrame = 2, Warmup = 120, MaxTicks = 36000;
        const int MaxCachedBodies = 20_000_000;     // 剛体数×保存する時点の数の上限(約560MB)
        const float Teleport = 10f;

        readonly MmdModel model;
        readonly MmdSkeleton skeleton;
        readonly List<(Vector3[] x, Quaternion[] q)> cache = new List<(Vector3[], Quaternion[])>();
        readonly int[] driving;          // 姿勢をボーンへ返す剛体(親のボーンから順)
        readonly Vector3[] targetX;
        readonly Quaternion[] targetQ;
        MmdSimWorld world;
        public string Warning { get; private set; }
        /// <summary>変えたら Invalidate を呼ぶ。</summary>
        public MmdSimSettings Settings = MmdSimSettings.Preset(0);

        public MmdPhysics(MmdModel model, MmdSkeleton skeleton)
        {
            this.model = model;
            this.skeleton = skeleton;
            var count = model.rigidBodies.Count;
            targetX = new Vector3[count];
            targetQ = new Quaternion[count];
            int Depth(int bone)
            {
                var depth = 0;
                while (bone >= 0 && depth <= skeleton.bones.Count) { bone = skeleton.bones[bone].parent; depth++; }
                return depth;
            }
            driving = Enumerable.Range(0, count)
                .Where(i => model.rigidBodies[i].mode != MmdModel.BodyMode.FollowBone && model.rigidBodies[i].bone >= 0 && model.rigidBodies[i].bone < skeleton.bones.Count)
                .GroupBy(i => model.rigidBodies[i].bone).Select(g => g.First())   // 1本のボーンに複数あるときは先の剛体
                .OrderBy(i => Depth(model.rigidBodies[i].bone)).ToArray();
        }

        /// <summary>モーションを差し替えたときに呼ぶ。</summary>
        public void Invalidate()
        {
            cache.Clear();
            world = null;
            Warning = null;
        }

        /// <summary>tick まで計算する。progress が false を返したら中断して false。</summary>
        public bool Prepare(int tick, Func<int, IBoneDriver, MmdPose> evaluate, Func<float, bool> progress = null, Func<bool> cancel = null)
        {
            var limit = Mathf.Min(MaxTicks, MaxCachedBodies / Mathf.Max(1, targetX.Length));
            if (tick >= limit) { Warning = $"長すぎるので、この位置では物理演算を行いません({limit / (VmdMotion.Fps * TicksPerFrame):0}秒まで)。"; return false; }
            var first = cache.Count;
            while (cache.Count <= tick)
            {
                if (cancel != null && cancel()) return false;
                var advance = new Advance(this, cancel);
                evaluate(cache.Count, advance);
                // 慣らしの途中でやめた状態は使い回さない
                if (advance.Aborted) { Invalidate(); return false; }
                if (progress != null && tick - first > 300 && cache.Count % 30 == 0 && !progress((cache.Count - first) / (float)(tick - first + 1))) return false;
            }
            return true;
        }

        /// <summary>計算済みの区間を補間して、ボーンへ反映する。frame は 30fps 基準。</summary>
        public IBoneDriver At(float frame) => new Apply(this, Mathf.Max(0, frame) * TicksPerFrame);

        void Targets(MmdPose pose)
        {
            for (int i = 0; i < targetX.Length; i++)
            {
                var body = model.rigidBodies[i];
                var rest = MmdSimWorld.Rotation(body.rotation);
                targetX[i] = body.position; targetQ[i] = rest;
                if (body.bone < 0 || body.bone >= skeleton.bones.Count) continue;
                var turn = pose.rotation[body.bone];
                var place = pose.position[body.bone] + turn * (body.position - skeleton.bones[body.bone].rest);
                var aim = turn * rest;
                // モーションの異常な値は使わず、基準の姿勢にする
                if (!float.IsFinite(place.sqrMagnitude) || !float.IsFinite(aim.x + aim.y + aim.z + aim.w)) continue;
                targetX[i] = place;
                targetQ[i] = aim;
            }
        }

        /// <summary>剛体の姿勢をボーンへ返す。位置合わせ(モード2)は回転だけを使う。</summary>
        void Give(int i, Vector3 x, Quaternion q, Action<int, Quaternion, Vector3?> set)
        {
            var body = model.rigidBodies[i];
            var turn = q * Quaternion.Inverse(MmdSimWorld.Rotation(body.rotation));
            var place = x - turn * (body.position - skeleton.bones[body.bone].rest);
            set(body.bone, turn, body.mode == MmdModel.BodyMode.Physics ? place : (Vector3?)null);
        }

        void Build()
        {
            world = new MmdSimWorld { Settings = Settings };
            foreach (var body in model.rigidBodies) world.Add(body);
            foreach (var joint in model.joints) world.Join(joint, world.bodies[joint.bodyA], world.bodies[joint.bodyB]);
        }

        sealed class Advance : IBoneDriver
        {
            readonly MmdPhysics p;
            readonly Func<bool> cancel;
            public bool Aborted { get; private set; }
            public Advance(MmdPhysics physics, Func<bool> cancelled) { p = physics; cancel = cancelled; }

            public void Drive(MmdPose pose, Action<int, Quaternion, Vector3?> set)
            {
                p.Targets(pose);
                var dt = 1f / (VmdMotion.Fps * TicksPerFrame);
                var restart = p.world == null;
                if (restart) p.Build();
                else
                    for (int i = 0; i < p.targetX.Length && !restart; i++)
                        restart = !p.world.bodies[i].Dynamic && (p.targetX[i] - p.world.bodies[i].toX).sqrMagnitude > Teleport * Teleport;
                if (restart)
                {
                    p.world.Reset(p.targetX, p.targetQ);
                    for (int k = 0; k < Warmup; k++)
                    {
                        if (cancel != null && cancel()) { Aborted = true; return; }
                        p.world.Step(dt, p.targetX, p.targetQ);
                    }
                }
                else p.world.Step(dt, p.targetX, p.targetQ);

                if (p.world.TooManyPairs) p.Warning = "衝突する剛体の組が多すぎるため、衝突は計算していません。";
                if (p.world.bodies.Any(b => !float.IsFinite(b.x.x + b.x.y + b.x.z + b.q.x + b.q.w)))
                {
                    p.Warning = "物理演算が発散したため、アニメーションの姿勢に戻しました。";
                    p.world.Reset(p.targetX, p.targetQ);
                }
                // 位置合わせの剛体は、親から決まるボーンの位置へ置き直す(速度は変えない)
                foreach (var i in p.driving)
                {
                    var body = p.world.bodies[i];
                    p.Give(i, body.x, body.q, set);
                    var source = p.model.rigidBodies[i];
                    if (source.mode == MmdModel.BodyMode.PhysicsAligned)
                        body.x = pose.position[source.bone] + pose.rotation[source.bone] * (source.position - p.skeleton.bones[source.bone].rest);
                }
                p.cache.Add((p.world.bodies.Select(b => b.x).ToArray(), p.world.bodies.Select(b => b.q).ToArray()));
            }
        }

        sealed class Apply : IBoneDriver
        {
            readonly MmdPhysics p;
            readonly float tick;
            public Apply(MmdPhysics physics, float at) { p = physics; tick = at; }

            public void Drive(MmdPose pose, Action<int, Quaternion, Vector3?> set)
            {
                if (p.cache.Count == 0) return;
                var a = Mathf.Min((int)tick, p.cache.Count - 1);
                var b = Mathf.Min(a + 1, p.cache.Count - 1);
                var t = Mathf.Clamp01(tick - a);
                foreach (var i in p.driving)
                    p.Give(i, Vector3.Lerp(p.cache[a].x[i], p.cache[b].x[i], t), Quaternion.Slerp(p.cache[a].q[i], p.cache[b].q[i], t), set);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>計算の設定。モードは定番の組み合わせで、どれも MMD 本体の動きを再現するものではない。</summary>
    [Serializable]
    public struct MmdSimSettings
    {
        public float gravity, dampingScale, minimumDamping;
        public int substeps, iterations;
        public bool ground;
        public Vector3 wind;                // 加速度(MMD の単位/秒²)

        public static readonly string[] Names = { "MMD互換重視", "自然な揺れ重視", "安定性重視", "軽量モード", "高精度モード", "カスタム" };
        public static readonly string[] Ids = { "mmd", "natural", "stable", "light", "precise" };

        public static MmdSimSettings Preset(int mode)
        {
            // gravity 98 は MMD の見た目に近いとされる値。122.5 は 1単位=8cm としたときの実際の重力
            var s = new MmdSimSettings { gravity = 98, dampingScale = 1, substeps = 8, iterations = 2, ground = true };
            if (mode == 1) { s.gravity = 122.5f; s.dampingScale = 0.85f; }
            else if (mode == 2) { s.substeps = 12; s.iterations = 4; s.minimumDamping = 0.6f; }
            else if (mode == 3) { s.substeps = 3; s.iterations = 1; }
            else if (mode == 4) { s.substeps = 16; s.iterations = 4; }
            return s;
        }
    }

    /// <summary>
    /// 剛体と6自由度の拘束を解く独自のソルバー。外部の物理エンジンは使わない。
    /// 方式は XPBD(Müller ほか "Detailed Rigid Body Simulation with Extended Position Based Dynamics", 2020)。
    /// 単位と座標は MMD のまま。剛体と Joint の項目の意味は PMX の仕様に従う。
    /// </summary>
    public sealed class MmdSimWorld
    {
        public sealed class Body
        {
            public Vector3 x, v, w, size, inertiaInverse;
            public Quaternion q = Quaternion.identity;
            public float massInverse, linearDamping, angularDamping, friction, restitution, reach;
            public int group, mask;
            public MmdModel.ShapeType shape;
            public bool Dynamic => massInverse > 0;

            internal Vector3 xPrev, predicted, fromX, toX;
            internal Quaternion qPrev, fromQ, toQ;
        }

        sealed class Link
        {
            public Body a, b;
            public Vector3 anchorA, anchorB, moveLower, moveUpper, turnLower, turnUpper, moveSpring, turnSpring;
            public Quaternion frameA, frameB;
        }

        struct Contact
        {
            public Body a, b;                 // b が null なら床
            public Vector3 rA, rB, normal;    // rA, rB は重心からのローカル位置。normal は a を押し出す向き
            public float depth, approach;
        }

        public MmdSimSettings Settings = MmdSimSettings.Preset(0);
        const float MaxPush = 30f, MaxSpeed = 1000f, MaxSpin = 60f;

        public const int MaxPairs = 200_000;       // 300剛体の総当たりでも約4.5万
        /// <summary>衝突の組が多すぎて、衝突を計算していない。</summary>
        public bool TooManyPairs { get; private set; }
        public readonly List<Body> bodies = new List<Body>();
        readonly List<Link> links = new List<Link>();
        readonly HashSet<(Body, Body)> joined = new HashSet<(Body, Body)>();
        List<(Body a, Body b)> pairs;
        readonly List<(Body a, Body b)> near = new List<(Body, Body)>();
        readonly List<Contact> contacts = new List<Contact>();

        public Body Add(MmdModel.RigidBody source)
        {
            var s = new Vector3(Mathf.Max(Mathf.Abs(source.size.x), 0.01f), Mathf.Max(Mathf.Abs(source.size.y), 0.01f), Mathf.Max(Mathf.Abs(source.size.z), 0.01f));
            var body = new Body
            {
                x = source.position, q = Rotation(source.rotation), size = s, shape = source.shape, group = source.group, mask = source.mask,
                linearDamping = Damping(source.linearDamping), angularDamping = Damping(source.angularDamping),
                friction = Mathf.Max(0, source.friction), restitution = Mathf.Clamp01(source.restitution),
            };
            body.reach = body.shape == MmdModel.ShapeType.Sphere ? s.x : body.shape == MmdModel.ShapeType.Box ? s.magnitude : s.x + source.size.y * 0.5f;
            if (source.mode != MmdModel.BodyMode.FollowBone)
            {
                var m = source.mass > 1e-4f ? source.mass : 1f;
                body.massInverse = 1 / m;
                Vector3 i;
                if (body.shape == MmdModel.ShapeType.Sphere) i = Vector3.one * (0.4f * m * s.x * s.x);
                else if (body.shape == MmdModel.ShapeType.Box) i = new Vector3(s.y * s.y + s.z * s.z, s.x * s.x + s.z * s.z, s.x * s.x + s.y * s.y) * (m / 3);
                else
                {
                    // 両端の半球を含めた長さの円柱で近似する
                    var length = Mathf.Max(0, source.size.y) + s.x * 4 / 3;
                    var side = m * (3 * s.x * s.x + length * length) / 12;
                    i = new Vector3(side, m * s.x * s.x / 2, side);
                }
                body.inertiaInverse = new Vector3(1 / Mathf.Max(i.x, 1e-5f), 1 / Mathf.Max(i.y, 1e-5f), 1 / Mathf.Max(i.z, 1e-5f));
            }
            body.toX = body.x;
            body.toQ = body.q;
            bodies.Add(body);
            pairs = null;
            return body;
        }

        float Damping(float value) => Mathf.Clamp01(Mathf.Max(value * Settings.dampingScale, Settings.minimumDamping));

        /// <summary>角度はラジアン。Y、X、Z の順の回転(Unity の Euler と同じ順)。</summary>
        public static Quaternion Rotation(Vector3 radians) => Quaternion.Euler(radians * Mathf.Rad2Deg);

        /// <summary>現在の(基準の)姿勢で Joint を付ける。下限が上限より大きい軸は制限なし。ばね定数 0 はばねなし。</summary>
        public void Join(MmdModel.Joint joint, Body a, Body b)
        {
            if (a == b) return;
            var frame = Rotation(joint.rotation);
            var ia = Quaternion.Inverse(a.q);
            var ib = Quaternion.Inverse(b.q);
            links.Add(new Link
            {
                a = a, b = b, anchorA = ia * (joint.position - a.x), anchorB = ib * (joint.position - b.x),
                frameA = ia * frame, frameB = ib * frame,
                moveLower = joint.moveLower, moveUpper = joint.moveUpper, turnLower = joint.turnLower, turnUpper = joint.turnUpper,
                moveSpring = joint.moveSpring, turnSpring = joint.turnSpring,
            });
            joined.Add((a, b));
            joined.Add((b, a));
            pairs = null;
        }

        /// <summary>両方が相手のグループを対象にしている組だけ衝突する(mask のビットが立っているグループが対象)。</summary>
        public static bool Collides(Body a, Body b) => (a.mask & 1 << b.group) != 0 && (b.mask & 1 << a.group) != 0;

        /// <summary>全ての剛体を指定の姿勢に置き、速度を消す。</summary>
        public void Reset(Vector3[] positions, Quaternion[] rotations)
        {
            for (int i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                b.x = b.xPrev = b.toX = positions[i];
                b.q = b.qPrev = b.toQ = rotations[i];
                b.v = b.w = Vector3.zero;
            }
        }

        /// <summary>dt 秒進める。ボーン追従の剛体は targets の姿勢へ動かす(動く剛体の要素は使わない)。</summary>
        public void Step(float dt, Vector3[] positions, Quaternion[] rotations)
        {
            if (pairs == null)
            {
                pairs = new List<(Body, Body)>();
                TooManyPairs = false;
                for (int i = 0; i < bodies.Count && !TooManyPairs; i++)
                    for (int j = i + 1; j < bodies.Count; j++)
                    {
                        Body a = bodies[i], b = bodies[j];
                        // Joint でつながる2つは衝突させない
                        if ((a.Dynamic || b.Dynamic) && Collides(a, b) && !joined.Contains((a, b))) pairs.Add(a.Dynamic ? (a, b) : (b, a));
                        if (pairs.Count > MaxPairs) { TooManyPairs = true; pairs.Clear(); break; }
                    }
            }
            for (int i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                if (b.Dynamic) continue;
                b.fromX = b.toX; b.fromQ = b.toQ;
                b.toX = positions[i]; b.toQ = rotations[i];
            }
            near.Clear();
            foreach (var pair in pairs)
            {
                var margin = pair.a.reach + pair.b.reach + 1 + (pair.a.v.magnitude + pair.b.v.magnitude) * dt;
                if ((pair.a.x - pair.b.x).sqrMagnitude <= margin * margin) near.Add(pair);
            }

            var substeps = Mathf.Clamp(Settings.substeps, 1, 64);
            var h = dt / substeps;
            for (int s = 1; s <= substeps; s++)
            {
                var t = s / (float)substeps;
                foreach (var b in bodies)
                {
                    b.xPrev = b.x; b.qPrev = b.q;
                    if (b.Dynamic)
                    {
                        b.v += (Settings.wind + Vector3.down * Settings.gravity) * h;
                        b.x += b.v * h;
                        b.predicted = b.x;
                        b.q = Turned(b.q, b.w * h);
                    }
                    else
                    {
                        b.x = Vector3.Lerp(b.fromX, b.toX, t);
                        b.q = Quaternion.Slerp(b.fromQ, b.toQ, t);
                        b.v = (b.x - b.xPrev) / h;
                        b.w = Spin(b.qPrev, b.q, h);
                    }
                }
                for (int k = 0; k < Mathf.Max(1, Settings.iterations); k++)
                    foreach (var link in links) Solve(link, h, k == 0);
                contacts.Clear();
                foreach (var (a, b) in near) Find(a, b);
                if (Settings.ground)
                    foreach (var b in bodies)
                        if (b.Dynamic && b.x.y < b.reach) Floor(b);
                for (int c = 0; c < contacts.Count; c++) Push(c, h);
                foreach (var b in bodies)
                {
                    if (!b.Dynamic) continue;
                    // 拘束で動かされた分だけ速度に足す(座標の差から作り直すと丸め誤差がたまる)
                    b.v += (b.x - b.predicted) / h;
                    b.w = Spin(b.qPrev, b.q, h);
                }
                foreach (var contact in contacts) Bounce(contact, h);
                foreach (var b in bodies)
                {
                    if (!b.Dynamic) continue;
                    b.v = Vector3.ClampMagnitude(b.v * Mathf.Pow(1 - b.linearDamping, h), MaxSpeed);
                    b.w = Vector3.ClampMagnitude(b.w * Mathf.Pow(1 - b.angularDamping, h), MaxSpin);
                }
            }
        }

        static Quaternion Turned(Quaternion q, Vector3 rotation)
        {
            var d = new Quaternion(rotation.x * 0.5f, rotation.y * 0.5f, rotation.z * 0.5f, 0) * q;
            return new Quaternion(q.x + d.x, q.y + d.y, q.z + d.z, q.w + d.w).normalized;
        }

        static Vector3 Spin(Quaternion from, Quaternion to, float h)
        {
            var d = to * Quaternion.Inverse(from);
            var v = new Vector3(d.x, d.y, d.z) * (2 / h);
            return d.w < 0 ? -v : v;
        }

        static Vector3 Inertia(Body b, Vector3 value) => b.q * Vector3.Scale(b.inertiaInverse, Quaternion.Inverse(b.q) * value);

        static float Weight(Body b, Vector3 r, Vector3 n)
        {
            if (b == null || !b.Dynamic) return 0;
            var arm = Vector3.Cross(r, n);
            return b.massInverse + Vector3.Dot(arm, Inertia(b, arm));
        }

        static void Nudge(Body b, Vector3 r, Vector3 p)
        {
            if (b == null || !b.Dynamic) return;
            b.x += p * b.massInverse;
            b.q = Turned(b.q, Inertia(b, Vector3.Cross(r, p)));
        }

        /// <summary>a の点を correction、b の点を逆向きに、質量と慣性に応じて分けて動かす。</summary>
        static void Move(Body a, Body b, Vector3 rA, Vector3 rB, Vector3 correction, float softness)
        {
            var c = correction.magnitude;
            if (c < 1e-7f) return;
            var n = correction / c;
            var total = Weight(a, rA, n) + Weight(b, rB, n) + softness;
            if (total <= 0) return;
            var p = n * (c / total);
            Nudge(a, rA, p);
            Nudge(b, rB, -p);
        }

        /// <summary>b を rotation(回転ベクトル)、a を逆向きに回す。</summary>
        static void Twist(Body a, Body b, Vector3 rotation, float softness)
        {
            var c = rotation.magnitude;
            if (c < 1e-6f) return;
            var n = rotation / c;
            var wa = a.Dynamic ? Vector3.Dot(n, Inertia(a, n)) : 0;
            var wb = b.Dynamic ? Vector3.Dot(n, Inertia(b, n)) : 0;
            var total = wa + wb + softness;
            if (total <= 0) return;
            var p = n * (c / total);
            if (b.Dynamic) b.q = Turned(b.q, Inertia(b, p));
            if (a.Dynamic) a.q = Turned(a.q, -Inertia(a, p));
        }

        static Vector3 Between(Quaternion from, Quaternion to)
        {
            var d = to * Quaternion.Inverse(from);
            if (d.w < 0) d = new Quaternion(-d.x, -d.y, -d.z, -d.w);
            var v = new Vector3(d.x, d.y, d.z);
            var s = v.magnitude;
            return s < 1e-7f ? v * 2 : v * (2 * Mathf.Atan2(s, d.w) / s);
        }

        /// <summary>
        /// 回転を各軸の角度(度)にする。同じ回転を表す組は2つあるので、制限からのはみ出しが小さいほうを使う
        /// (X が ±90度を超えても、他の軸が 180度回ったことにしない)。複数の軸が同時に大きく回る場合の精度は限られる。
        /// </summary>
        static Vector3 Angles(Link l, Quaternion relative)
        {
            var e = relative.eulerAngles;
            var first = new Vector3(Mathf.DeltaAngle(0, e.x), Mathf.DeltaAngle(0, e.y), Mathf.DeltaAngle(0, e.z));
            var second = new Vector3(Mathf.DeltaAngle(0, 180 - e.x), Mathf.DeltaAngle(0, e.y + 180), Mathf.DeltaAngle(0, e.z + 180));
            float Cost(Vector3 v)
            {
                var cost = 0f;
                for (int i = 0; i < 3; i++)
                    cost += Mathf.Abs(v[i] - Limit(v[i], l.turnLower[i] * Mathf.Rad2Deg, l.turnUpper[i] * Mathf.Rad2Deg)) * 1000 + Mathf.Abs(v[i]);
                return cost;
            }
            return Cost(second) < Cost(first) ? second : first;
        }

        static float Limit(float value, float lower, float upper) => lower > upper ? value : Mathf.Clamp(value, lower, upper);

        static void Solve(Link l, float h, bool springs)
        {
            var qa = l.a.q * l.frameA;
            var e = Angles(l, Quaternion.Inverse(qa) * (l.b.q * l.frameB));
            var target = Vector3.zero;
            var limited = false;
            for (int i = 0; i < 3; i++)
            {
                target[i] = Limit(e[i], l.turnLower[i] * Mathf.Rad2Deg, l.turnUpper[i] * Mathf.Rad2Deg);
                limited |= Mathf.Abs(target[i] - e[i]) > 1e-3f;
            }
            if (limited) Twist(l.a, l.b, Between(l.b.q * l.frameB, qa * Quaternion.Euler(target)), 0);
            // ばね(柔らかい拘束)は副ステップごとに1回だけ解く。繰り返すと反復回数の分だけ硬くなる
            for (int i = 0; i < 3 && springs; i++)
            {
                if (l.turnSpring[i] <= 0) continue;
                var free = Angles(l, Quaternion.Inverse(l.a.q * l.frameA) * (l.b.q * l.frameB));
                free[i] = 0;
                Twist(l.a, l.b, Between(l.b.q * l.frameB, l.a.q * l.frameA * Quaternion.Euler(free)), 1 / (l.turnSpring[i] * h * h));
            }

            for (int i = -1; i < 3; i++)
            {
                if (i >= 0 && (!springs || l.moveSpring[i] <= 0)) continue;
                qa = l.a.q * l.frameA;
                Vector3 rA = l.a.q * l.anchorA, rB = l.b.q * l.anchorB;
                var d = Quaternion.Inverse(qa) * (l.b.x + rB - (l.a.x + rA));
                var error = Vector3.zero;
                if (i < 0)
                    for (int k = 0; k < 3; k++) error[k] = d[k] - Limit(d[k], l.moveLower[k], l.moveUpper[k]);
                else error[i] = d[i];
                Move(l.a, l.b, rA, rB, qa * error, i < 0 ? 0 : 1 / (l.moveSpring[i] * h * h));
            }
        }

        // ---- 衝突 ----

        static void Segment(Body b, out Vector3 p0, out Vector3 p1)
        {
            var half = b.shape == MmdModel.ShapeType.Capsule ? b.q * new Vector3(0, Mathf.Max(0, b.reach - b.size.x), 0) : Vector3.zero;
            p0 = b.x - half;
            p1 = b.x + half;
        }

        static Vector3 OnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            var d = b - a;
            var l = d.sqrMagnitude;
            return l < 1e-10f ? a : a + d * Mathf.Clamp01(Vector3.Dot(p - a, d) / l);
        }

        static void Closest(Vector3 p0, Vector3 p1, Vector3 q0, Vector3 q1, out Vector3 p, out Vector3 q)
        {
            // 凸な2つの線分は、交互に最近点を取ると最近の組に近づく
            p = (p0 + p1) * 0.5f;
            q = OnSegment(q0, q1, p);
            for (int i = 0; i < 6; i++)
            {
                p = OnSegment(p0, p1, q);
                q = OnSegment(q0, q1, p);
            }
        }

        void Record(Body a, Body b, Vector3 onA, Vector3 onB, Vector3 normal, float depth)
        {
            var rA = onA - a.x;
            var rB = b == null ? onB : onB - b.x;
            var velocity = a.v + Vector3.Cross(a.w, rA);
            if (b != null) velocity -= b.v + Vector3.Cross(b.w, rB);
            contacts.Add(new Contact
            {
                a = a, b = b, normal = normal, depth = depth, approach = Vector3.Dot(velocity, normal),
                rA = Quaternion.Inverse(a.q) * rA, rB = b == null ? onB : Quaternion.Inverse(b.q) * rB,
            });
        }

        void Find(Body a, Body b)
        {
            var limit = a.reach + b.reach;
            if ((a.x - b.x).sqrMagnitude > limit * limit) return;
            bool boxA = a.shape == MmdModel.ShapeType.Box, boxB = b.shape == MmdModel.ShapeType.Box;
            if (!boxA && !boxB)
            {
                Segment(a, out var a0, out var a1);
                Segment(b, out var b0, out var b1);
                Closest(a0, a1, b0, b1, out var p, out var q);
                var d = p - q;
                var length = d.magnitude;
                var depth = a.size.x + b.size.x - length;
                if (depth <= 0) return;
                var n = length > 1e-6f ? d / length : Vector3.up;
                Record(a, b, p - n * a.size.x, q + n * b.size.x, n, depth);
            }
            else if (boxA && boxB)
            {
                Corners(a, b, false);
                Corners(b, a, true);
            }
            else
            {
                Body box = boxA ? a : b, round = boxA ? b : a;
                Segment(round, out var s0, out var s1);
                var inverse = Quaternion.Inverse(box.q);
                Vector3 l0 = inverse * (s0 - box.x), l1 = inverse * (s1 - box.x), h = box.size;
                var p = (l0 + l1) * 0.5f;
                Vector3 c = p;
                for (int i = 0; i < 8; i++)
                {
                    c = new Vector3(Mathf.Clamp(p.x, -h.x, h.x), Mathf.Clamp(p.y, -h.y, h.y), Mathf.Clamp(p.z, -h.z, h.z));
                    p = OnSegment(l0, l1, c);
                }
                var d = p - c;
                var length = d.magnitude;
                Vector3 n;
                float depth;
                if (length > 1e-5f) { n = d / length; depth = round.size.x - length; }
                else
                {
                    // 中心線が箱の中にある: 一番近い面から押し出す
                    var axis = 0;
                    for (int i = 1; i < 3; i++) if (h[i] - Mathf.Abs(p[i]) < h[axis] - Mathf.Abs(p[axis])) axis = i;
                    n = Vector3.zero;
                    n[axis] = p[axis] < 0 ? -1 : 1;
                    depth = h[axis] - Mathf.Abs(p[axis]) + round.size.x;
                    c = p;
                    c[axis] = n[axis] * h[axis];
                }
                if (depth <= 0) return;
                var world = box.q * n;
                var onRound = box.x + box.q * p - world * round.size.x;
                var onBox = box.x + box.q * c;
                if (round == a) Record(a, b, onRound, onBox, world, depth);
                else Record(a, b, onBox, onRound, -world, depth);
            }
        }

        /// <summary>corner の角が box の中にあれば接触にする(辺どうしの接触は扱わない)。</summary>
        void Corners(Body corner, Body box, bool swapped)
        {
            var inverse = Quaternion.Inverse(box.q);
            for (int k = 0; k < 8; k++)
            {
                var world = corner.x + corner.q * Vector3.Scale(corner.size, new Vector3((k & 1) * 2 - 1, (k & 2) - 1, (k >> 1 & 2) - 1));
                var p = inverse * (world - box.x);
                var axis = -1;
                var depth = float.MaxValue;
                for (int i = 0; i < 3; i++)
                {
                    var inside = box.size[i] - Mathf.Abs(p[i]);
                    if (inside <= 0) { axis = -1; break; }
                    if (inside < depth) { depth = inside; axis = i; }
                }
                if (axis < 0) continue;
                var n = Vector3.zero;
                n[axis] = p[axis] < 0 ? -1 : 1;
                var face = p;
                face[axis] = n[axis] * box.size[axis];
                var normal = box.q * n;
                var onBox = box.x + box.q * face;
                if (swapped) Record(box, corner, onBox, world, -normal, depth);
                else Record(corner, box, world, onBox, normal, depth);
            }
        }

        void Floor(Body b)
        {
            void Point(Vector3 p)
            {
                if (p.y < 0) Record(b, null, p, new Vector3(p.x, 0, p.z), Vector3.up, -p.y);
            }
            if (b.shape == MmdModel.ShapeType.Box)
                for (int k = 0; k < 8; k++) Point(b.x + b.q * Vector3.Scale(b.size, new Vector3((k & 1) * 2 - 1, (k & 2) - 1, (k >> 1 & 2) - 1)));
            else
            {
                Segment(b, out var p0, out var p1);
                Point(p0 - Vector3.up * b.size.x);
                if (b.shape == MmdModel.ShapeType.Capsule) Point(p1 - Vector3.up * b.size.x);
            }
        }

        void Push(int index, float h)
        {
            var c = contacts[index];
            Vector3 rA = c.a.q * c.rA, rB = c.b == null ? Vector3.zero : c.b.q * c.rB;
            // この副ステップで先に解いた分を引いた、残りのめり込み
            var onA = c.a.x + rA;
            var onB = c.b == null ? c.rB : c.b.x + rB;
            var depth = Mathf.Min(c.depth, Vector3.Dot(onB - onA, c.normal));
            if (depth <= 0) { c.depth = 0; contacts[index] = c; return; }
            depth = Mathf.Min(depth, MaxPush * h);
            Move(c.a, c.b, rA, rB, c.normal * depth, 0);

            var friction = Friction(c);
            rA = c.a.q * c.rA;
            var slide = c.a.x + rA - (c.a.xPrev + c.a.qPrev * c.rA);
            if (c.b != null)
            {
                rB = c.b.q * c.rB;
                slide -= c.b.x + rB - (c.b.xPrev + c.b.qPrev * c.rB);
            }
            slide -= c.normal * Vector3.Dot(slide, c.normal);
            if (slide.magnitude < friction * depth) Move(c.a, c.b, rA, rB, -slide, 0);
            c.depth = depth;
            contacts[index] = c;
        }

        static float Friction(Contact c) => c.b == null ? c.a.friction : Mathf.Sqrt(c.a.friction * c.b.friction);

        void Bounce(Contact c, float h)
        {
            if (c.depth <= 0) return;
            Vector3 rA = c.a.q * c.rA, rB = c.b == null ? Vector3.zero : c.b.q * c.rB;
            var velocity = c.a.v + Vector3.Cross(c.a.w, rA);
            if (c.b != null) velocity -= c.b.v + Vector3.Cross(c.b.w, rB);
            var normal = Vector3.Dot(velocity, c.normal);
            var slide = velocity - c.normal * normal;
            var speed = slide.magnitude;
            var change = speed > 1e-6f ? -slide / speed * Mathf.Min(Friction(c) * c.depth / h, speed) : Vector3.zero;
            var e = c.b == null ? c.a.restitution : c.a.restitution * c.b.restitution;
            // 重力の数ステップ分より遅い接近は跳ね返さない(静止したときに震えないように)
            var wanted = c.approach < -2 * Settings.gravity * h ? -e * c.approach : Mathf.Max(c.approach, 0);
            change += c.normal * (wanted - normal);
            var size = change.magnitude;
            if (size < 1e-7f) return;
            var n = change / size;
            var total = Weight(c.a, rA, n) + Weight(c.b, rB, n);
            if (total <= 0) return;
            var impulse = n * (size / total);
            Kick(c.a, rA, impulse);
            Kick(c.b, rB, -impulse);
        }

        static void Kick(Body b, Vector3 r, Vector3 impulse)
        {
            if (b == null || !b.Dynamic) return;
            b.v += impulse * b.massInverse;
            b.w += Inertia(b, Vector3.Cross(r, impulse));
        }
    }
}

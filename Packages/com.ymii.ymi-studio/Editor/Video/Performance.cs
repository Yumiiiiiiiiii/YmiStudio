using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>
    /// 時刻とキーの列から値を返す曲線。通過点で速度が途切れず、行き過ぎない(単調3次)。
    /// 同じ値が続く区間は完全に止まる。
    /// </summary>
    public sealed class Curve1
    {
        readonly float[] t, v, m;

        /// <summary>時刻, 値, 時刻, 値, … の順に指定する。</summary>
        public Curve1(params float[] pairs)
        {
            var n = pairs.Length / 2;
            t = new float[n]; v = new float[n]; m = new float[n];
            for (int i = 0; i < n; i++) { t[i] = pairs[i * 2]; v[i] = pairs[i * 2 + 1]; }
            for (int i = 1; i < n - 1; i++)
            {
                var a = (v[i] - v[i - 1]) / (t[i] - t[i - 1]);
                var b = (v[i + 1] - v[i]) / (t[i + 1] - t[i]);
                if (a * b <= 0) continue;
                // 区間の長さで重みを付けた調和平均(Fritsch–Carlson)
                var h0 = t[i] - t[i - 1]; var h1 = t[i + 1] - t[i];
                m[i] = 3 * (h0 + h1) / ((2 * h1 + h0) / a + (h1 + 2 * h0) / b);
            }
        }

        public float At(float time)
        {
            var n = t.Length;
            if (n == 0) return 0;
            if (time <= t[0]) return v[0];
            if (time >= t[n - 1]) return v[n - 1];
            var i = 0;
            while (t[i + 1] < time) i++;
            var h = t[i + 1] - t[i];
            var u = (time - t[i]) / h; var u2 = u * u; var u3 = u2 * u;
            return (2 * u3 - 3 * u2 + 1) * v[i] + (u3 - 2 * u2 + u) * h * m[i] + (-2 * u3 + 3 * u2) * v[i + 1] + (u3 - u2) * h * m[i + 1];
        }
    }

    /// <summary>腕の目標。向きは x=体の外側, y=上, z=前(左右で自動的に鏡像)。</summary>
    public sealed class ArmTarget
    {
        public Vector3 upper, forearm, palm;
        public string pose;          // 指定すると、そのポーズの腕の形を目標にする

        /// <summary>elevation: 下ろした状態を0度とする挙上角。plane: 0=真横, 90=正面。</summary>
        public static ArmTarget Angles(float elevation, float plane, Vector3 forearm, Vector3 palm)
        {
            var e = elevation * Mathf.Deg2Rad; var p = plane * Mathf.Deg2Rad;
            return new ArmTarget
            {
                upper = new Vector3(Mathf.Cos(p) * Mathf.Sin(e), -Mathf.Cos(e), Mathf.Sin(p) * Mathf.Sin(e)),
                forearm = forearm.normalized, palm = palm.normalized,
            };
        }

        public static ArmTarget Pose(string id) => new ArmTarget { pose = id };
    }

    /// <summary>ある時刻の腕1本。重みが0なら元の立ち姿のまま。</summary>
    public struct ArmFrame
    {
        public ArmTarget target;
        public float upper, elbow, palm;       // 0..1 の混ざり具合。関節ごとに時間をずらす
        public float swing;                    // 前腕を体の横方向の面で振る角度(度)。+で外側
        public float upperSwing;               // 上腕の挙上の上乗せ(度)
        public float elbowAdd;                 // 肘の曲げの上乗せ(度)
        public float clavicleUp, clavicleForward;
        public float wristFlex, wristDeviation; // +で掌側へ / +で外側へ(度)
        public float[] curl;                   // 親指〜小指 0..1。nullなら元の手の形
        public float spread;
    }

    /// <summary>ある時刻の演技。立ち姿への上乗せとして指定する。</summary>
    public sealed class PerformanceFrame
    {
        public string basePose = PoseLibrary.MotionBase;
        public Vector3 hipsOffset, hips, spine, chest, neck, head;   // 角度は(うつむき, 右向き, 右へ傾く)
        public ArmFrame left, right;
        public float expression = 1f;
        public string face;                     // 途中で差し替える表情(ウインクなど)          // 表情の強さに掛ける
        public float eyeYaw, eyePitch;
    }

    public static class PerformanceSolver
    {
        static readonly Dictionary<HumanBodyBones, int> none = new Dictionary<HumanBodyBones, int>();

        struct ArmShape { public Vector3 upper, bend, palm; public float flex; }

        public static void Apply(AvatarRig rig, ActorState actor, PerformanceFrame f)
        {
            var mirror = actor.mirror;
            var armL = mirror ? f.right : f.left;
            var armR = mirror ? f.left : f.right;
            Vector3 M(Vector3 e) => mirror ? new Vector3(e.x, -e.y, -e.z) : e;

            var hand = new HandState(rig);
            // ポーズから腕の形を借りる場合は、先に解いて控える
            var borrowedL = Borrow(rig, actor, armL.target, false, hand);
            var borrowedR = Borrow(rig, actor, armR.target, true, hand);

            var source = PoseLibrary.Get(f.basePose);
            var pose = Copy(source);
            // PoseSolver は mirror のときに角度と左右を反転するので、上乗せは反転前の値で足す
            pose.hipsOffset += f.hipsOffset;
            pose.hips += f.hips; pose.spine += f.spine; pose.chest += f.chest; pose.neck += f.neck; pose.head += f.head;
            actor.poseId = source.id;
            PoseSolver.Apply(rig, actor, pose);

            var body = rig.Root.transform.rotation * Quaternion.Euler(0, mirror ? -pose.bodyYaw : pose.bodyYaw, 0);
            Arm(rig, false, armL, borrowedL, body, hand);
            Arm(rig, true, armR, borrowedR, body, hand);

            if (f.face != null) actor.expressionId = mirror && f.face.EndsWith("_r") ? f.face.Substring(0, f.face.Length - 1) + "l" : f.face;
            actor.expressionWeight *= f.expression;
            actor.eyeYaw += mirror ? -f.eyeYaw : f.eyeYaw;
            actor.eyePitch += f.eyePitch;
        }

        static PoseDef Copy(PoseDef p) => new PoseDef
        {
            id = p.id, name = p.name, expression = p.expression, bodyYaw = p.bodyYaw, hips = p.hips, hipsOffset = p.hipsOffset,
            spine = p.spine, chest = p.chest, neck = p.neck, head = p.head, shoulderLiftL = p.shoulderLiftL, shoulderLiftR = p.shoulderLiftR,
            seatHeight = p.seatHeight, lift = p.lift, keepFeet = p.keepFeet, left = p.left, right = p.right, legL = p.legL, legR = p.legR,
        };

        /// <summary>腕と手の軸。初期姿勢(Tポーズ)で一度だけ測る。</summary>
        sealed class HandState
        {
            public readonly PoseSolver.HandRest rest;
            public readonly Vector3[] fingerLocal = new Vector3[2], palmLocal = new Vector3[2];
            public readonly Vector3[] armLocal = new Vector3[2], bendLocal = new Vector3[2];

            public HandState(AvatarRig rig)
            {
                rig.ResetPose();
                rest = new PoseSolver.HandRest(rig);
                var front = rig.Animator.transform.forward;
                for (int s = 0; s < 2; s++)
                {
                    var right = s == 1;
                    var upper = rig.Bone(right ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
                    var lower = rig.Bone(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
                    var h = rig.Bone(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                    if (upper == null || lower == null || h == null) continue;
                    var arm = (lower.position - upper.position).normalized;
                    armLocal[s] = Quaternion.Inverse(upper.rotation) * arm;
                    // 腕は肘から先が前へ曲がる
                    bendLocal[s] = Quaternion.Inverse(upper.rotation) * Vector3.ProjectOnPlane(front, arm).normalized;
                    var middle = rig.Bone(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
                    var fingers = middle != null ? (middle.position - h.position).normalized : (right ? Vector3.right : Vector3.left);
                    var palm = Vector3.ProjectOnPlane(Vector3.down, fingers).normalized;
                    fingerLocal[s] = Quaternion.Inverse(h.rotation) * fingers;
                    palmLocal[s] = Quaternion.Inverse(h.rotation) * palm;
                }
            }
        }

        static ArmShape? Borrow(AvatarRig rig, ActorState actor, ArmTarget target, bool right, HandState hands)
        {
            if (target?.pose == null) return null;
            var pose = PoseLibrary.Get(target.pose);
            var keep = actor.poseId;
            actor.poseId = pose.id;
            PoseSolver.Apply(rig, actor, pose);
            actor.poseId = keep;
            var body = rig.Root.transform.rotation * Quaternion.Euler(0, actor.mirror ? -pose.bodyYaw : pose.bodyYaw, 0);
            return Read(rig, right, body, hands);
        }

        static Transform Bone(AvatarRig rig, bool right, HumanBodyBones l, HumanBodyBones r) => rig.Bone(right ? r : l);

        static ArmShape Read(AvatarRig rig, bool right, Quaternion body, HandState hands)
        {
            var upper = Bone(rig, right, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm);
            var lower = Bone(rig, right, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm);
            var hand = Bone(rig, right, HumanBodyBones.LeftHand, HumanBodyBones.RightHand);
            var u = (lower.position - upper.position).normalized;
            var f = (hand.position - lower.position).normalized;
            var bend = Vector3.ProjectOnPlane(f, u);
            if (bend.sqrMagnitude < 0.003f) bend = Vector3.ProjectOnPlane(body * Vector3.forward, u);
            var inverse = Quaternion.Inverse(body);
            Vector3 Local(Vector3 v) { var l = inverse * v; if (!right) l.x = -l.x; return l.normalized; }
            return new ArmShape
            {
                upper = Local(u), bend = Local(bend), flex = Vector3.Angle(u, f),
                palm = Local(hand.rotation * hands.palmLocal[right ? 1 : 0]),
            };
        }

        static void Arm(AvatarRig rig, bool right, ArmFrame a, ArmShape? borrowed, Quaternion body, HandState hands)
        {
            var upper = Bone(rig, right, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm);
            var lower = Bone(rig, right, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm);
            var hand = Bone(rig, right, HumanBodyBones.LeftHand, HumanBodyBones.RightHand);
            var shoulder = Bone(rig, right, HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder);
            if (upper == null || lower == null || hand == null) return;
            // 何も指定がない腕は触らない(体に触れている手の位置を保つ)
            if (a.target == null && a.elbowAdd == 0 && a.clavicleUp == 0 && a.curl == null) return;
            var s = right ? 1 : 0;

            // 元の立ち姿の腕の形(混ざり具合が0のときは、これがそのまま再現される)
            var from = Read(rig, right, body, hands);
            var to = from;
            if (a.target != null)
            {
                if (borrowed.HasValue) to = borrowed.Value;
                else
                {
                    var u = a.target.upper.normalized;
                    var fore = a.target.forearm.normalized;
                    var bend = Vector3.ProjectOnPlane(fore, u);
                    if (bend.sqrMagnitude < 0.003f) bend = Vector3.ProjectOnPlane(Vector3.forward, u);
                    to = new ArmShape { upper = u, bend = bend.normalized, flex = Vector3.Angle(u, fore), palm = a.target.palm };
                }
            }

            var dirU = Vector3.Slerp(from.upper, to.upper, a.upper).normalized;
            if (a.upperSwing != 0)
            {
                var axis = Vector3.Cross(Vector3.down, dirU);
                if (axis.sqrMagnitude > 1e-4f) dirU = Quaternion.AngleAxis(a.upperSwing, axis.normalized) * dirU;
            }
            var dirB = Vector3.ProjectOnPlane(Vector3.Slerp(from.bend, to.bend, a.upper), dirU).normalized;
            var flex = Mathf.Clamp(Mathf.LerpUnclamped(from.flex, to.flex, a.elbow) + a.elbowAdd, 1f, Mathf.Max(150f, from.flex));
            var dirF = Mathf.Cos(flex * Mathf.Deg2Rad) * dirU + Mathf.Sin(flex * Mathf.Deg2Rad) * dirB;
            // 手を振る往復は、前腕の向きを体の正面から見た面で回す。肘の曲げと上腕のねじりに自然に分かれる
            if (a.swing != 0)
            {
                dirF = Quaternion.AngleAxis(-a.swing, Vector3.forward) * dirF;
                var bend = Vector3.ProjectOnPlane(dirF, dirU);
                if (bend.sqrMagnitude > 0.003f) { dirB = bend.normalized; flex = Vector3.Angle(dirU, dirF); }
            }

            // 向きから組み立てた腕は、元の立ち姿とねじりがわずかに違う。元の形を組み立てた場合との差を
            // 控えておき、腕が上がるにつれて消していく(急なねじれを作らない)
            Quaternion restS = shoulder != null ? shoulder.localRotation : Quaternion.identity;
            Quaternion baseUpper = upper.localRotation, baseLower = lower.localRotation, baseHand = hand.localRotation;

            void Build(Vector3 u, Vector3 b, Vector3 f, float twist, float clavicleUp, float clavicleForward)
            {
                Vector3 World(Vector3 v) { if (!right) v.x = -v.x; return body * v; }
                var wu = World(u); var wb = World(b); var wf = World(f);

                // 骨の長さを変えず、回転だけを書く。初期姿勢の腕の軸と「肘が曲がる側」を基準にする
                upper.localRotation = rig.RestLocal(upper);
                lower.localRotation = rig.RestLocal(lower);
                hand.localRotation = rig.RestLocal(hand);
                if (shoulder != null)
                {
                    shoulder.localRotation = restS;
                    shoulder.rotation = Quaternion.AngleAxis(right ? -clavicleForward : clavicleForward, body * Vector3.up) *
                                        Quaternion.AngleAxis(right ? clavicleUp : -clavicleUp, body * Vector3.forward) * shoulder.rotation;
                }
                upper.rotation = Quaternion.LookRotation(wu, wb) * Quaternion.Inverse(Quaternion.LookRotation(hands.armLocal[s], hands.bendLocal[s]));
                lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, wf) * lower.rotation;

                // 回内・回外は、前腕と手首で分担してねじる
                var axis = (hand.position - lower.position).normalized;
                lower.rotation = Quaternion.AngleAxis(twist * 0.65f, axis) * lower.rotation;
                hand.rotation = Quaternion.AngleAxis(twist * 0.35f, axis) * hand.rotation;
            }

            var flex0 = from.flex * Mathf.Deg2Rad;
            var fromFore = Mathf.Cos(flex0) * from.upper + Mathf.Sin(flex0) * from.bend;
            var flex1 = to.flex * Mathf.Deg2Rad;
            var toBend = Vector3.ProjectOnPlane(to.bend, to.upper).normalized;
            // 掌を目標へ向けるねじりの角度を、始点と終点で測っておく。途中は角度を補間する
            // (毎回その場で向きから求めると、180度をまたぐ瞬間に手首がひっくり返る)
            float Twist(Vector3 u, Vector3 b, Vector3 f, Vector3 p)
            {
                Build(u, b, f, 0, 0, 0);
                var axis = (hand.position - lower.position).normalized;
                var now = Vector3.ProjectOnPlane(hand.rotation * hands.palmLocal[s], axis);
                var world = p; if (!right) world.x = -world.x;
                var want = Vector3.ProjectOnPlane(body * world, axis);
                return now.sqrMagnitude > 0.02f && want.sqrMagnitude > 0.02f ? Vector3.SignedAngle(now, want, axis) : 0;
            }
            var toTwist = Twist(to.upper, toBend, Mathf.Cos(flex1) * to.upper + Mathf.Sin(flex1) * toBend, to.palm);
            var fromTwist = Twist(from.upper, from.bend, fromFore, from.palm);
            toTwist = fromTwist + Mathf.DeltaAngle(fromTwist, toTwist);
            Build(from.upper, from.bend, fromFore, fromTwist, 0, 0);
            var fixUpper = Quaternion.Inverse(upper.localRotation) * baseUpper;
            var fixLower = Quaternion.Inverse(lower.localRotation) * baseLower;
            var fixHand = Quaternion.Inverse(hand.localRotation) * baseHand;
            Build(dirU, dirB, dirF, Mathf.LerpUnclamped(fromTwist, toTwist, a.palm), a.clavicleUp, a.clavicleForward);
            var raise = Mathf.Clamp01(a.upper);
            upper.localRotation *= Quaternion.Slerp(fixUpper, Quaternion.identity, raise);
            lower.localRotation *= Quaternion.Slerp(fixLower, Quaternion.identity, Mathf.Clamp01(a.elbow));
            hand.localRotation *= Quaternion.Slerp(fixHand, Quaternion.identity, Mathf.Clamp01(a.palm));

            // 手首の曲げは前腕に対する角度
            var finger = hand.rotation * hands.fingerLocal[s];
            var normal = Vector3.ProjectOnPlane(hand.rotation * hands.palmLocal[s], finger).normalized;
            var flexAxis = Vector3.Cross(finger, normal);
            if (flexAxis.sqrMagnitude > 1e-4f) hand.rotation = Quaternion.AngleAxis(a.wristFlex, flexAxis.normalized) * hand.rotation;
            if (a.wristDeviation != 0)
            {
                var outward = body * (right ? Vector3.right : Vector3.left);
                var sign = Mathf.Sign(Vector3.Dot(Vector3.Cross(normal, finger), outward));
                hand.rotation = Quaternion.AngleAxis(a.wristDeviation * sign, normal) * hand.rotation;
            }

            if (a.curl != null)
                hands.rest.Shape(rig, right, new HandPreset("performance", "", a.spread, a.curl[0], a.curl[1], a.curl[2], a.curl[3], a.curl[4]));
        }
    }
}

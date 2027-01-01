using System.Collections.Generic;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>PoseDefをHumanoidに適用する。ボーンのローカル軸には依存しない。</summary>
    public static partial class PoseSolver
    {
        class Limb
        {
            public Transform root, mid, end;
            public Vector3 bendLocal;          // 初期姿勢での曲がる側(rootローカル)
        }

        public static void Apply(AvatarRig rig, ActorState actor, PoseDef pose)
        {
            rig.ResetPose();
            var holder = rig.Root.transform;
            holder.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            holder.localScale = Vector3.one;
            var clone = rig.Animator.transform;
            clone.localPosition = Vector3.zero;
            clone.localRotation = Quaternion.identity;

            var user = actor.poseId == "user" || actor.poseId == "clip" || actor.poseId == Mmd.MmdPlayer.PoseId;
            var hand = new HandRest(rig);

            if (actor.poseId == "user" && actor.userPose?.muscles != null) ApplyUser(rig, actor.userPose);
            else if (actor.poseId == "clip" && !string.IsNullOrEmpty(actor.clipPath)) ApplyClip(rig, actor);
            else if (actor.poseId == Mmd.MmdPlayer.PoseId && !string.IsNullOrEmpty(actor.clipPath)) Mmd.MmdPlayer.Pose(rig, actor);
            else ApplyDef(rig, actor, pose, hand);

            var left = !string.IsNullOrEmpty(actor.handLeft) ? actor.handLeft : user ? null : (actor.mirror ? pose.right.hand : pose.left.hand);
            var right = !string.IsNullOrEmpty(actor.handRight) ? actor.handRight : user ? null : (actor.mirror ? pose.left.hand : pose.right.hand);
            if (left != null) hand.Shape(rig, false, left);
            if (right != null) hand.Shape(rig, true, right);

            foreach (var o in actor.boneOffsets)
            {
                var t = rig.Bone((HumanBodyBones)o.bone);
                if (t != null) t.rotation = Quaternion.Euler(o.euler) * t.rotation;
            }

            // 配置
            holder.position = actor.position;
            holder.rotation = Quaternion.Euler(0, actor.yaw, 0);
            holder.localScale = Vector3.one * Mathf.Clamp(actor.scale, 0.2f, 3f);
        }

        static void ApplyUser(AvatarRig rig, UserPose pose)
        {
            using (var handler = new HumanPoseHandler(rig.Animator.avatar, rig.Animator.transform))
            {
                var p = new HumanPose();
                handler.GetHumanPose(ref p);
                p.bodyPosition = pose.bodyPosition;
                p.bodyRotation = pose.bodyRotation;
                for (int i = 0; i < p.muscles.Length && i < pose.muscles.Length; i++) p.muscles[i] = pose.muscles[i];
                handler.SetHumanPose(ref p);
            }
        }

        public static UserPose Capture(AvatarRig rig)
        {
            var holder = rig.Root.transform;
            var pos = holder.position; var rot = holder.rotation;
            holder.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            try
            {
                using (var handler = new HumanPoseHandler(rig.Animator.avatar, rig.Animator.transform))
                {
                    var p = new HumanPose();
                    handler.GetHumanPose(ref p);
                    return new UserPose { bodyPosition = p.bodyPosition, bodyRotation = p.bodyRotation, muscles = (float[])p.muscles.Clone() };
                }
            }
            finally { holder.SetPositionAndRotation(pos, rot); }
        }

        static void ApplyClip(AvatarRig rig, ActorState actor)
        {
            var clip = UnityEditor.AssetDatabase.LoadAssetAtPath<AnimationClip>(actor.clipPath);
            if (clip == null) return;
            rig.Animator.enabled = true;
            clip.SampleAnimation(rig.Animator.gameObject, actor.clipTime);
            rig.Animator.enabled = false;
        }

        /// <summary>手首を指定位置へ近づける。腕は伸ばさず、届かない分は残す。戻り値は残った距離。</summary>
        public static float Reach(AvatarRig rig, bool right, Vector3 wrist, float weight)
        {
            var upper = rig.Bone(right ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
            var lower = rig.Bone(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
            var hand = rig.Bone(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            var limb = new Limb { root = upper, mid = lower, end = hand };
            // 肘は今の曲がる向きを保つ
            var axis = hand.position - upper.position;
            var pole = Vector3.ProjectOnPlane(lower.position - upper.position, axis);
            if (pole.sqrMagnitude < 1e-5f) pole = Vector3.ProjectOnPlane(Vector3.down + Vector3.back, axis);
            limb.bendLocal = Quaternion.Inverse(upper.rotation) * -pole.normalized;
            var rotation = hand.rotation;
            var goal = Vector3.Lerp(hand.position, wrist, Mathf.Clamp01(weight));
            Solve(limb, goal, pole.normalized);
            hand.rotation = rotation;
            return Vector3.Distance(hand.position, goal);
        }

        static Vector3 Side(Vector3 v, bool right) => new Vector3(right ? v.x : -v.x, v.y, v.z);

        static void ApplyDef(AvatarRig rig, ActorState actor, PoseDef pose, HandRest hand)
        {
            var mirror = actor.mirror;
            Vector3 M(Vector3 e) => mirror ? new Vector3(e.x, -e.y, -e.z) : e;

            // 初期姿勢で曲げ方向を記録(腕は前へ、膝は後ろへ曲がる)
            var armL = MakeLimb(rig, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, Vector3.forward);
            var armR = MakeLimb(rig, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, Vector3.forward);
            var legL = MakeLimb(rig, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, Vector3.back);
            var legR = MakeLimb(rig, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, Vector3.back);

            var hipsBone = rig.Bone(HumanBodyBones.Hips);
            var footRestL = legL.end.position; var footRestR = legR.end.position;
            var footRotL = legL.end.rotation; var footRotR = legR.end.rotation;
            var hipsRest = hipsBone.position;

            var yaw = Quaternion.Euler(0, mirror ? -pose.bodyYaw : pose.bodyYaw, 0);
            var bodyRoot = rig.Animator.transform;
            bodyRoot.rotation = yaw;
            footRestL = yaw * footRestL; footRestR = yaw * footRestR;
            footRotL = yaw * footRotL; footRotR = yaw * footRotR;

            Vector3 Dir(Vector3 v) => yaw * v;

            // 腰
            var hipsOffset = pose.hipsOffset; if (mirror) hipsOffset.x = -hipsOffset.x;
            var hipsPos = yaw * hipsRest + Dir(hipsOffset * rig.LegLength);
            if (pose.seatHeight >= 0) hipsPos.y = pose.seatHeight * rig.LegLength + rig.Height * 0.055f;
            hipsPos.y -= actor.crouch * rig.LegLength;
            hipsBone.position = hipsPos;
            Turn(hipsBone, yaw, M(pose.hips));

            // 胴体
            Turn(rig.Bone(HumanBodyBones.Spine), yaw, M(pose.spine));
            var chestBone = rig.Bone(HumanBodyBones.Chest) ?? rig.Bone(HumanBodyBones.Spine);
            Turn(chestBone, yaw, M(pose.chest));

            // 脚
            var specL = mirror ? pose.legR : pose.legL;
            var specR = mirror ? pose.legL : pose.legR;
            SolveLeg(rig, legL, false, specL, footRestL, footRotL, yaw, actor.footLeftOffset, pose);
            SolveLeg(rig, legR, true, specR, footRestR, footRotR, yaw, actor.footRightOffset, pose);

            // 接地: 座り/浮遊でなければ、低い方の足首を元の高さに合わせる
            if (pose.seatHeight < 0 && !pose.keepFeet && actor.crouch <= 0)
            {
                var low = Mathf.Min(legL.end.position.y, legR.end.position.y);
                hipsBone.position += Vector3.up * (rig.FootHeight - low + pose.lift * rig.LegLength);
            }

            // 頭(腕のアンカーより先に)
            var neck = rig.Bone(HumanBodyBones.Neck);
            var head = rig.Bone(HumanBodyBones.Head);
            if (neck != null) Turn(neck, yaw, M(pose.neck));
            var headRestRot = head.rotation;
            Turn(head, yaw, M(pose.head));
            var headDelta = head.rotation * Quaternion.Inverse(headRestRot);

            var upL = mirror ? pose.shoulderLiftR : pose.shoulderLiftL;
            var upR = mirror ? pose.shoulderLiftL : pose.shoulderLiftR;
            var armSpecL = mirror ? pose.right : pose.left;
            var armSpecR = mirror ? pose.left : pose.right;
            SolveArm(rig, armL, false, armSpecL, upL, yaw, headDelta * yaw, actor.handLeftOffset, hand);
            SolveArm(rig, armR, true, armSpecR, upR, yaw, headDelta * yaw, actor.handRightOffset, hand);
        }

        static void Turn(Transform bone, Quaternion frame, Vector3 euler)
        {
            if (bone == null || euler == Vector3.zero) return;
            var delta = Quaternion.AngleAxis(euler.y, Vector3.up) *
                        Quaternion.AngleAxis(euler.x, Vector3.right) *
                        Quaternion.AngleAxis(-euler.z, Vector3.forward);
            bone.rotation = frame * delta * Quaternion.Inverse(frame) * bone.rotation;
        }

        static Limb MakeLimb(AvatarRig rig, HumanBodyBones a, HumanBodyBones b, HumanBodyBones c, Vector3 bend)
        {
            var limb = new Limb { root = rig.Bone(a), mid = rig.Bone(b), end = rig.Bone(c) };
            limb.bendLocal = Quaternion.Inverse(limb.root.rotation) * bend;
            return limb;
        }

        static void Solve(Limb limb, Vector3 target, Vector3 pole)
        {
            var a = limb.root.position;
            var ab = Vector3.Distance(a, limb.mid.position);
            var bc = Vector3.Distance(limb.mid.position, limb.end.position);
            var to = target - a;
            var dir = to.sqrMagnitude > 1e-8f ? to.normalized : Vector3.down;
            // 伸び切りを避ける
            var d = Mathf.Clamp(to.magnitude, Mathf.Abs(ab - bc) + 0.02f, (ab + bc) * 0.995f);
            var n = Vector3.ProjectOnPlane(pole, dir);
            if (n.sqrMagnitude < 1e-6f) n = Vector3.ProjectOnPlane(Vector3.back, dir);
            n.Normalize();
            var cos = Mathf.Clamp((ab * ab + d * d - bc * bc) / (2 * ab * d), -1, 1);
            var elbow = a + (dir * cos + n * Mathf.Sqrt(1 - cos * cos)) * ab;

            limb.root.rotation = Quaternion.FromToRotation(limb.mid.position - a, elbow - a) * limb.root.rotation;

            // 上腕/太もものねじりを肘・膝の曲がる面に合わせる
            var axis = (limb.mid.position - a).normalized;
            var current = Vector3.ProjectOnPlane(limb.root.rotation * limb.bendLocal, axis);
            var wanted = Vector3.ProjectOnPlane(-n, axis);
            if (current.sqrMagnitude > 1e-4f && wanted.sqrMagnitude > 1e-4f)
            {
                var twist = Mathf.Clamp(Vector3.SignedAngle(current, wanted, axis), -110f, 110f);
                // 曲がりが浅いほどねじりの影響を弱める
                var bend = Mathf.Clamp01(Mathf.Sqrt(1 - cos * cos) * 2.5f);
                limb.root.rotation = Quaternion.AngleAxis(twist * bend, axis) * limb.root.rotation;
            }

            var end = a + dir * d;
            limb.mid.rotation = Quaternion.FromToRotation(limb.end.position - limb.mid.position, end - limb.mid.position) * limb.mid.rotation;
        }

        static void SolveLeg(AvatarRig rig, Limb leg, bool right, LegSpec spec, Vector3 rest, Quaternion restRot,
            Quaternion yaw, Vector3 userOffset, PoseDef pose)
        {
            var target = rest + yaw * (Side(spec.foot, right) * rig.LegLength) + userOffset;
            if (pose.seatHeight >= 0) target.y = rig.FootHeight + spec.foot.y * rig.LegLength + userOffset.y;
            Solve(leg, target, yaw * Side(spec.knee, right).normalized);
            var footYaw = Quaternion.AngleAxis(right ? spec.footYaw : -spec.footYaw, Vector3.up);
            var pitch = Quaternion.AngleAxis(spec.footPitch, yaw * footYaw * Vector3.right);
            leg.end.rotation = pitch * yaw * footYaw * Quaternion.Inverse(yaw) * restRot;
        }

        static void SolveArm(AvatarRig rig, Limb arm, bool right, ArmSpec spec, float shoulderLift,
            Quaternion body, Quaternion headFrame, Vector3 userOffset, HandRest hand)
        {
            var shoulder = rig.Bone(right ? HumanBodyBones.RightShoulder : HumanBodyBones.LeftShoulder);
            var head = rig.Bone(HumanBodyBones.Head);
            var chestBone = rig.Bone(HumanBodyBones.Chest) ?? rig.Bone(HumanBodyBones.Spine);
            var hips = rig.Bone(HumanBodyBones.Hips);

            var headSpace = spec.anchor == Anchor.Head || spec.anchor == Anchor.Chin;
            var frame = headSpace ? headFrame : body;
            var unit = headSpace ? rig.HeadUnit : rig.ArmLength;

            Vector3 Origin()
            {
                switch (spec.anchor)
                {
                    case Anchor.Head: return head.position + headFrame * Vector3.up * rig.HeadUnit * 0.5f;
                    case Anchor.Chin: return head.position + headFrame * new Vector3(0, -0.02f, 0.05f) * (rig.Height / 1.35f);
                    case Anchor.Chest: return chestBone.position + body * Vector3.up * rig.Height * 0.05f;
                    case Anchor.Waist: return hips.position + body * Vector3.up * rig.Height * 0.07f;
                    case Anchor.Hips: return hips.position;
                    case Anchor.Floor: return new Vector3(hips.position.x, 0, hips.position.z);
                    default: return arm.root.position;
                }
            }

            var offset = Side(spec.offset, right);
            // 肩基準でない場合、x は体の中心からの距離
            var target = Origin() + frame * (offset * unit) + userOffset;

            if (shoulder != null)
            {
                // 肩の追従: 手が上がる/前に出るほど肩を少し動かす
                var raise = Mathf.Clamp01((target.y - arm.root.position.y) / rig.ArmLength + 0.35f);
                var lift = raise * 14f + shoulderLift;
                var forward = body * Vector3.forward;
                shoulder.rotation = Quaternion.AngleAxis(right ? lift : -lift, forward) * shoulder.rotation;
                target = Origin() + frame * (offset * unit) + userOffset;
            }

            var fingerDir = (frame * Side(spec.fingers, right)).normalized;
            var palmDir = (frame * Side(spec.palm, right)).normalized;
            Solve(arm, target, body * Side(spec.elbow, right).normalized);
            hand.Orient(arm.mid, arm.end, right, fingerDir, palmDir);
        }

        /// <summary>初期姿勢での手の向きと指の軸。</summary>
        public class HandRest
        {
            readonly Vector3[] fingerLocal = new Vector3[2], palmLocal = new Vector3[2];
            readonly Dictionary<Transform, (Quaternion local, Vector3 curl, Vector3 spread)> joints
                = new Dictionary<Transform, (Quaternion, Vector3, Vector3)>();

            public HandRest(AvatarRig rig)
            {
                for (int s = 0; s < 2; s++)
                {
                    var right = s == 1;
                    var hand = rig.Bone(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                    if (hand == null) continue;
                    var middle = rig.Bone(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
                    var little = rig.Bone(right ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
                    var thumb = rig.Bone(right ? HumanBodyBones.RightThumbProximal : HumanBodyBones.LeftThumbProximal);
                    var fdir = middle != null ? (middle.position - hand.position).normalized : (right ? Vector3.right : Vector3.left);
                    var palm = Vector3.ProjectOnPlane(Vector3.down, fdir).normalized;
                    fingerLocal[s] = Quaternion.Inverse(hand.rotation) * fdir;
                    palmLocal[s] = Quaternion.Inverse(hand.rotation) * palm;

                    for (int f = 0; f < 5; f++)
                    {
                        var chain = Chain(rig, right, f);
                        if (chain[0] == null) continue;
                        var next = chain[1] != null ? chain[1].position : chain[0].position + fdir * 0.03f;
                        var dir = (next - chain[0].position).normalized;
                        var toward = palm;
                        if (f == 0 && thumb != null && little != null)
                            toward = ((little.position - thumb.position).normalized + palm * 0.6f).normalized;
                        var curl = Vector3.Cross(dir, toward).normalized;
                        var spread = palm;
                        foreach (var j in chain)
                        {
                            if (j == null) continue;
                            var inv = Quaternion.Inverse(j.rotation);
                            joints[j] = (j.localRotation, inv * curl, inv * spread);
                        }
                    }
                }
            }

            static Transform[] Chain(AvatarRig rig, bool right, int finger)
            {
                var first = (right ? HumanBodyBones.RightThumbProximal : HumanBodyBones.LeftThumbProximal) + finger * 3;
                return new[] { rig.Bone(first), rig.Bone(first + 1), rig.Bone(first + 2) };
            }

            public void Orient(Transform forearm, Transform hand, bool right, Vector3 fingers, Vector3 palm)
            {
                int s = right ? 1 : 0;
                palm = Vector3.ProjectOnPlane(palm, fingers).normalized;
                if (palm.sqrMagnitude < 0.1f) palm = Vector3.ProjectOnPlane(Vector3.down, fingers).normalized;
                var target = Quaternion.LookRotation(fingers, palm) *
                             Quaternion.Inverse(Quaternion.LookRotation(fingerLocal[s], palmLocal[s]));

                // 手首の捻りの大部分は前腕に分担させる
                var axis = (hand.position - forearm.position).normalized;
                var nowPalm = Vector3.ProjectOnPlane(hand.rotation * palmLocal[s], axis);
                var wantPalm = Vector3.ProjectOnPlane(target * palmLocal[s], axis);
                if (nowPalm.sqrMagnitude > 0.05f && wantPalm.sqrMagnitude > 0.05f)
                {
                    var twist = Mathf.Clamp(Vector3.SignedAngle(nowPalm, wantPalm, axis), -130, 130);
                    forearm.rotation = Quaternion.AngleAxis(twist * 0.65f, axis) * forearm.rotation;
                }
                // 手首の曲げ過ぎを制限する
                var forearmDir = (hand.position - forearm.position).normalized;
                var targetFinger = target * fingerLocal[s];
                var angle = Vector3.Angle(forearmDir, targetFinger);
                const float limit = 70f;
                if (angle > limit)
                    target = Quaternion.FromToRotation(targetFinger,
                        Vector3.RotateTowards(forearmDir, targetFinger, limit * Mathf.Deg2Rad, 0)) * target;
                hand.rotation = target;
            }

            public void Shape(AvatarRig rig, bool right, string presetId) => Shape(rig, right, HandPresets.Get(presetId));

            public void Shape(AvatarRig rig, bool right, HandPreset preset)
            {
                for (int f = 0; f < 5; f++)
                {
                    var chain = Chain(rig, right, f);
                    for (int j = 0; j < 3; j++)
                    {
                        var bone = chain[j];
                        if (bone == null || !joints.TryGetValue(bone, out var rest)) continue;
                        var max = f == 0 ? (j == 0 ? 32f : j == 1 ? 38f : 55f) : (j == 0 ? 80f : j == 1 ? 95f : 70f);
                        var rot = rest.local * Quaternion.AngleAxis(preset.curl[f] * max, rest.curl);
                        if (j == 0)
                        {
                            float spread = f == 0 ? 0 : (f - 2.2f) * preset.spread * 9f;
                            rot = Quaternion.AngleAxis(0, Vector3.up) * rot;
                            // 開きは掌の法線まわり。左右で回転方向が逆
                            rot *= Quaternion.AngleAxis(right ? -spread : spread, rest.spread);
                        }
                        bone.localRotation = rot;
                    }
                }
            }
        }
    }
}

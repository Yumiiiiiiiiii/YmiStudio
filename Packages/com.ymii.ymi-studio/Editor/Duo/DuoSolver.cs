using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>2人のポーズ適用後に、距離の調整・視線・接触を解く。骨は伸ばさない。</summary>
    public static class DuoSolver
    {
        /// <summary>直近の解で、接触ごとに残った距離(m)。</summary>
        public static readonly List<(Contact contact, float error)> Errors = new List<(Contact, float)>();
        const float MaxStep = 0.3f;     // 自動で寄せる距離の上限(1人あたり)

        static Vector3 Up(AvatarRig rig) => Vector3.up * rig.HeadUnit;
        public static Vector3 FaceCenter(AvatarRig rig) => rig.Bone(HumanBodyBones.Head).position + Up(rig) * 0.35f;

        public static Vector3 FocusPoint(IList<AvatarRig> rigs, int actor, Vector3 fallback)
        {
            if (rigs.Count == 0) return fallback;
            if (actor >= 0 && actor < rigs.Count) return FaceCenter(rigs[actor]);
            if (rigs.Count == 1) return FaceCenter(rigs[0]);
            return (FaceCenter(rigs[0]) + FaceCenter(rigs[1])) * 0.5f;
        }

        public static void Apply(IList<AvatarRig> rigs, ShotState state)
        {
            Errors.Clear();
            var duo = rigs.Count > 1;
            var contacts = duo ? state.contacts.Where(c => c.Active(state)).ToList() : new List<Contact>();

            if (contacts.Count > 0 && state.autoDistance) Approach(rigs, state, contacts);

            for (int i = 0; i < rigs.Count; i++)
            {
                var actor = state.actors[i];
                if (actor.gaze == GazeMode.Partner && duo) Look(rigs[i], actor, FaceCenter(rigs[1 - i]), 0.75f, 50);
                else if (actor.gaze == GazeMode.Point) Look(rigs[i], actor, state.gazePoint, 0.75f, 50);
                else if (actor.gaze == GazeMode.Pose) Look(rigs[i], actor, FaceCenter(rigs[i]) + rigs[i].Bone(HumanBodyBones.Head).rotation * Quaternion.Inverse(rigs[i].HeadRest) * Vector3.forward, 0, 0);
            }

            // 手を合わせる接触(Meet)は、動かす前の両方の位置から中間点を決める
            var meets = contacts.ToDictionary(c => c, c => Target(rigs, state, c));
            foreach (var c in contacts)
            {
                if (c.limb == Limb.Body) continue;
                var rig = rigs[c.actor];
                var right = c.limb == Limb.RightHand;
                // ロックした腕は動かさない(残りの距離は表示する)
                if (PartLocks.ArmLocked(state.actors[c.actor], right)) continue;
                var hand = rig.Bone(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                // 合わせるのは手首ではなく手のひら
                var wrist = meets[c] - (StudioSession.Palm(rig, right) - hand.position);
                PoseSolver.Reach(rig, right, wrist, c.weight);
            }
            // 残りの距離は、両方の手が動き終わってから測る
            foreach (var c in contacts)
            {
                if (c.limb == Limb.Body) continue;
                var right = c.limb == Limb.RightHand;
                var target = meets[c];
                // 自分の腕がロックされた「手を合わせる」接触は、合わせに来た相手の手との距離
                if (!c.locked && (c.point == BodyPoint.MeetLeft || c.point == BodyPoint.MeetRight) && PartLocks.ArmLocked(state.actors[c.actor], right))
                    target = StudioSession.Palm(rigs[1 - c.actor], c.point == BodyPoint.MeetRight) + c.offset * rigs[1 - c.actor].HeadUnit;
                Errors.Add((c, Vector3.Distance(StudioSession.Palm(rigs[c.actor], right), target)));
            }
        }

        public static Vector3 Target(IList<AvatarRig> rigs, ShotState state, Contact c)
        {
            if (c.locked) return c.world;
            var other = rigs[1 - c.actor];
            var facing = Quaternion.Euler(0, state.actors[1 - c.actor].yaw, 0);
            var u = other.HeadUnit * Mathf.Max(0.2f, state.actors[1 - c.actor].scale);
            Vector3 B(HumanBodyBones b) => (other.Bone(b) ?? other.Bone(HumanBodyBones.Spine)).position;
            var head = B(HumanBodyBones.Head);
            var headTurn = other.Bone(HumanBodyBones.Head).rotation * Quaternion.Inverse(other.HeadRest);
            var chest = B(HumanBodyBones.Chest);
            var hips = B(HumanBodyBones.Hips);
            Vector3 p;
            switch (c.point)
            {
                case BodyPoint.LeftHand: p = StudioSession.Palm(other, false); break;
                case BodyPoint.RightHand: p = StudioSession.Palm(other, true); break;
                case BodyPoint.LeftShoulder: p = B(HumanBodyBones.LeftUpperArm) + Vector3.up * u * 0.18f; break;
                case BodyPoint.RightShoulder: p = B(HumanBodyBones.RightUpperArm) + Vector3.up * u * 0.18f; break;
                case BodyPoint.LeftUpperArm: p = Vector3.Lerp(B(HumanBodyBones.LeftUpperArm), B(HumanBodyBones.LeftLowerArm), 0.6f); break;
                case BodyPoint.RightUpperArm: p = Vector3.Lerp(B(HumanBodyBones.RightUpperArm), B(HumanBodyBones.RightLowerArm), 0.6f); break;
                case BodyPoint.LeftForearm: p = Vector3.Lerp(B(HumanBodyBones.LeftLowerArm), B(HumanBodyBones.LeftHand), 0.5f); break;
                case BodyPoint.RightForearm: p = Vector3.Lerp(B(HumanBodyBones.RightLowerArm), B(HumanBodyBones.RightHand), 0.5f); break;
                case BodyPoint.HeadTop: p = head + headTurn * new Vector3(0, u * 0.95f, 0); break;
                case BodyPoint.LeftCheek: p = head + headTurn * new Vector3(-u * 0.42f, u * 0.22f, u * 0.3f); break;
                case BodyPoint.RightCheek: p = head + headTurn * new Vector3(u * 0.42f, u * 0.22f, u * 0.3f); break;
                case BodyPoint.Forehead: p = head + headTurn * new Vector3(0, u * 0.6f, u * 0.55f); break;
                case BodyPoint.BackUpper: p = chest - facing * Vector3.forward * u * 0.6f; break;
                case BodyPoint.LeftWaist: p = Vector3.Lerp(hips, chest, 0.45f) - facing * Vector3.right * u * 0.55f; break;
                case BodyPoint.RightWaist: p = Vector3.Lerp(hips, chest, 0.45f) + facing * Vector3.right * u * 0.55f; break;
                case BodyPoint.Chest: p = chest + facing * Vector3.forward * u * 0.55f; break;
                case BodyPoint.Knees: p = (B(HumanBodyBones.LeftLowerLeg) + B(HumanBodyBones.RightLowerLeg)) * 0.5f; break;
                default:
                {
                    // Meet: 自分の手と、相手の指定した手の中間
                    var mine = StudioSession.Palm(rigs[c.actor], c.limb == Limb.RightHand);
                    var theirs = StudioSession.Palm(other, c.point == BodyPoint.MeetRight);
                    // 相手の腕がロックされていれば、相手の手の位置へ自分が合わせる
                    p = PartLocks.ArmLocked(state.actors[1 - c.actor], c.point == BodyPoint.MeetRight) ? theirs : (mine + theirs) * 0.5f;
                    return p + c.offset * u;
                }
            }
            return p + facing * (c.offset * u);
        }

        /// <summary>腕が届かない分だけ、2人を水平方向に寄せる。</summary>
        static void Approach(IList<AvatarRig> rigs, ShotState state, List<Contact> contacts)
        {
            var moved = 0f;
            var axis = Vector3.ProjectOnPlane(rigs[1].Bone(HumanBodyBones.Hips).position - rigs[0].Bone(HumanBodyBones.Hips).position, Vector3.up);
            if (axis.magnitude < 0.05f) return;
            axis.Normalize();
            for (int pass = 0; pass < 3; pass++)
            {
                var excess = 0f;
                foreach (var c in contacts)
                {
                    if (c.limb == Limb.Body || c.locked) continue;
                    var rig = rigs[c.actor];
                    var right = c.limb == Limb.RightHand;
                    var upper = rig.Bone(right ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm).position;
                    var lower = rig.Bone(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm).position;
                    var hand = rig.Bone(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand).position;
                    var length = Vector3.Distance(upper, lower) + Vector3.Distance(lower, hand) + Vector3.Distance(hand, StudioSession.Palm(rig, right));
                    excess = Mathf.Max(excess, Vector3.Distance(upper, Target(rigs, state, c)) - length * 0.95f);
                }
                if (excess < 0.01f) return;
                // 相手の体に埋まらないように、腰どうしは一定以上近づけない
                var gap = Vector3.ProjectOnPlane(rigs[1].Bone(HumanBodyBones.Hips).position - rigs[0].Bone(HumanBodyBones.Hips).position, Vector3.up).magnitude;
                var step = Mathf.Min(excess * 0.55f, MaxStep - moved, Mathf.Max(0, gap - rigs[0].Height * 0.16f) * 0.5f);
                if (step <= 0.001f) return;
                rigs[0].Root.transform.position += axis * step;
                rigs[1].Root.transform.position -= axis * step;
                moved += step;
            }
        }

        /// <summary>顔と目を指定の点へ向ける。</summary>
        public static void Look(AvatarRig rig, ActorState actor, Vector3 point, float headWeight, float headLimit, bool legacy = false)
        {
            var head = rig.Bone(HumanBodyBones.Head);
            var toPoint = (point - (head.position + Vector3.up * rig.HeadUnit * 0.35f)).normalized;
            // HeadRest は立ち位置の向きなしで取ってあるので、この積に本人の向きはすでに含まれる。
            // legacy はカメラ目線だけ: 以前に保存した撮影設定の見た目を変えないため、向きを重ねる旧来の式を使う
            var headForward = head.rotation * Quaternion.Inverse(rig.HeadRest) * (legacy ? rig.Root.transform.rotation * Vector3.forward : Vector3.forward);
            if (headWeight > 0)
            {
                var turn = Quaternion.FromToRotation(headForward, toPoint);
                turn.ToAngleAxis(out var angle, out var axis);
                if (angle > 180) angle -= 360;
                var amount = Mathf.Clamp(angle * headWeight, -headLimit, headLimit);
                // 大きく向くときは首にも分ける
                var neck = rig.Bone(HumanBodyBones.Neck);
                if (neck != null && headLimit > 30)
                {
                    neck.rotation = Quaternion.AngleAxis(amount * 0.35f, axis) * neck.rotation;
                    amount *= 0.65f;
                }
                head.rotation = Quaternion.AngleAxis(amount, axis) * head.rotation;
            }
            if (actor.headYaw != 0 || actor.headPitch != 0 || actor.headRoll != 0)
            {
                var frame = rig.Root.transform.rotation;
                head.rotation = frame * Quaternion.AngleAxis(actor.headYaw, Vector3.up) * Quaternion.AngleAxis(actor.headPitch, Vector3.right) *
                                Quaternion.AngleAxis(-actor.headRoll, Vector3.forward) * Quaternion.Inverse(frame) * head.rotation;
            }

            var headDelta = head.rotation * Quaternion.Inverse(rig.HeadRest);
            foreach (var (bone, rest) in new[] { (rig.Bone(HumanBodyBones.LeftEye), rig.LeftEyeRest), (rig.Bone(HumanBodyBones.RightEye), rig.RightEyeRest) })
            {
                if (bone == null) continue;
                bone.rotation = headDelta * rest;
                // 両目を同じ角度だけ回し、寄り目にしない
                var want = Quaternion.Inverse(headDelta) * toPoint;
                var yaw = Mathf.Clamp(Mathf.Atan2(want.x, want.z) * Mathf.Rad2Deg * actor.eyesToCamera, -9, 9) + actor.eyeYaw;
                var pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(want.y, -1, 1)) * Mathf.Rad2Deg * actor.eyesToCamera, -6, 6) - actor.eyePitch;
                var up = headDelta * Vector3.up;
                var right = headDelta * Vector3.right;
                bone.rotation = Quaternion.AngleAxis(yaw, up) * Quaternion.AngleAxis(pitch, right) * bone.rotation;
            }
        }
    }
}

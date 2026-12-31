using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>元骨格の姿勢をHumanoidへ移す。ボーンのローカル軸には依存せず、ワールドの回転量を移す。</summary>
    public static class MmdRetarget
    {
        /// <summary>Humanoidボーン → MMDボーン名(左右は L/R を置き換える)。twist があれば捩りを半分ずつ分ける。</summary>
        public static readonly (HumanBodyBones bone, string mmd, string twist)[] Defaults = Build();

        static (HumanBodyBones, string, string)[] Build()
        {
            var list = new List<(HumanBodyBones, string, string)>
            {
                (HumanBodyBones.Hips, "下半身", null), (HumanBodyBones.Spine, "上半身", null), (HumanBodyBones.Chest, "上半身2", null),
                (HumanBodyBones.UpperChest, "上半身3", null), (HumanBodyBones.Neck, "首", null), (HumanBodyBones.Head, "頭", null),
                (HumanBodyBones.LeftEye, "左目", null), (HumanBodyBones.RightEye, "右目", null),
            };
            foreach (var (side, l) in new[] { ("Left", "左"), ("Right", "右") })
            {
                HumanBodyBones B(string n) => (HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), side + n);
                list.Add((B("Shoulder"), l + "肩", null));
                list.Add((B("UpperArm"), l + "腕", l + "腕捩"));
                list.Add((B("LowerArm"), l + "ひじ", l + "手捩"));
                list.Add((B("Hand"), l + "手首", null));
                list.Add((B("UpperLeg"), l + "足", null));
                list.Add((B("LowerLeg"), l + "ひざ", null));
                list.Add((B("Foot"), l + "足首", null));
                list.Add((B("Toes"), l + "つま先", null));
                for (int i = 0; i < 3; i++) list.Add((B("Thumb" + new[] { "Proximal", "Intermediate", "Distal" }[i]), l + "親指" + i, null));
                foreach (var (finger, name) in new[] { ("Index", "人指"), ("Middle", "中指"), ("Ring", "薬指"), ("Little", "小指") })
                    for (int i = 0; i < 3; i++) list.Add((B(finger + new[] { "Proximal", "Intermediate", "Distal" }[i]), l + name + (i + 1), null));
            }
            return list.ToArray();
        }

        /// <summary>Tポーズにしたときの基準。アバターの向きは +Z、holder は原点。</summary>
        sealed class Rest
        {
            public readonly Dictionary<Transform, Quaternion> local = new Dictionary<Transform, Quaternion>();
            public readonly Dictionary<HumanBodyBones, Quaternion> world = new Dictionary<HumanBodyBones, Quaternion>();
            public Vector3 hipMiddle, hips;
            public readonly Vector3[] ankle = new Vector3[2];
            public float leg, torso;
        }

        static readonly ConditionalWeakTable<AvatarRig, Rest> rests = new ConditionalWeakTable<AvatarRig, Rest>();

        static Rest Calibrate(AvatarRig rig)
        {
            // ResetPose 済みの状態から作る
            if (rests.TryGetValue(rig, out var cached))
            {
                foreach (var kv in cached.local) if (kv.Key != null) kv.Key.localRotation = kv.Value;
                return cached;
            }
            var rest = new Rest();
            var humanoid = new HashSet<Transform>();
            for (var b = HumanBodyBones.Hips; b < HumanBodyBones.LastBone; b++)
                if (rig.Bone(b) != null) humanoid.Add(rig.Bone(b));

            // Avatarに記録されたTポーズ。名前が一致するHumanoidボーンだけ回転を戻す
            var recorded = new Dictionary<string, Quaternion>();
            foreach (var s in rig.Animator.avatar.humanDescription.skeleton) recorded[s.name] = s.rotation;
            foreach (var t in humanoid.OrderBy(Depth))
                if (recorded.TryGetValue(t.name, out var q)) t.localRotation = q;

            // 腕は真横、脚は真下へそろえる(記録が使えないリグの保険。Tポーズなら変化しない)
            void Aim(HumanBodyBones from, HumanBodyBones to, Vector3 direction)
            {
                var a = rig.Bone(from); var c = rig.Bone(to);
                if (a == null || c == null) return;
                var now = c.position - a.position;
                if (now.sqrMagnitude > 1e-8f) a.rotation = Quaternion.FromToRotation(now, direction) * a.rotation;
            }
            Aim(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, Vector3.left);
            Aim(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, Vector3.left);
            Aim(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, Vector3.right);
            Aim(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, Vector3.right);

            foreach (var t in humanoid) rest.local[t] = t.localRotation;
            for (var b = HumanBodyBones.Hips; b < HumanBodyBones.LastBone; b++)
                if (rig.Bone(b) != null) rest.world[b] = rig.Bone(b).rotation;
            Vector3 P(HumanBodyBones b) => rig.Bone(b).position;
            rest.hips = P(HumanBodyBones.Hips);
            rest.hipMiddle = (P(HumanBodyBones.LeftUpperLeg) + P(HumanBodyBones.RightUpperLeg)) * 0.5f;
            rest.ankle[0] = P(HumanBodyBones.LeftFoot);
            rest.ankle[1] = P(HumanBodyBones.RightFoot);
            rest.leg = Vector3.Distance(P(HumanBodyBones.LeftUpperLeg), P(HumanBodyBones.LeftLowerLeg))
                + Vector3.Distance(P(HumanBodyBones.LeftLowerLeg), P(HumanBodyBones.LeftFoot));
            rest.torso = Vector3.Distance(P(HumanBodyBones.LeftUpperArm), P(HumanBodyBones.RightUpperArm)) * 0.36f;
            rests.Add(rig, rest);
            return rest;
        }

        static int Depth(Transform t)
        {
            var d = 0;
            while (t.parent != null) { d++; t = t.parent; }
            return d;
        }

        /// <summary>MMD(正面 -Z) → Unity(正面 +Z)。鏡映ではなく180度の回転。</summary>
        public static Vector3 Convert(Vector3 p) => new Vector3(-p.x, p.y, -p.z);
        public static Quaternion Convert(Quaternion q) => new Quaternion(-q.x, q.y, -q.z, q.w);

        /// <summary>
        /// rig は ResetPose 済みで holder が原点にあること。motion の seconds 秒の姿勢を作る。
        /// </summary>
        public static void Apply(AvatarRig rig, VmdMotion motion, MmdSettings s, double seconds, bool mirror, MmdMapping map = null)
        {
            if (motion == null || !motion.HasBones) return;
            var rest = Calibrate(rig);
            var skeleton = MmdLibrary.Skeleton(s);
            var frame = Mathf.Max(0, (float)(seconds * VmdMotion.Fps));
            var pose = MmdPose.Evaluate(skeleton, motion, frame, mirror, s.ikMode);

            // 腕の初期姿勢の違い(元はAポーズ、アバターはTポーズ)
            var angle = skeleton.armAngle * Mathf.Deg2Rad;
            var armL = Quaternion.FromToRotation(Vector3.left, new Vector3(-Mathf.Cos(angle), -Mathf.Sin(angle), 0));
            var armR = Quaternion.FromToRotation(Vector3.right, new Vector3(Mathf.Cos(angle), -Mathf.Sin(angle), 0));

            var names = new Dictionary<HumanBodyBones, (string mmd, string twist)>();
            foreach (var (bone, mmd, twist) in Defaults) names[bone] = (mmd, twist);
            if (map != null)
                foreach (var e in map.bones)
                    if (Enum.TryParse(e.human, out HumanBodyBones b)) names[b] = (MmdText.Normalize(e.mmd), null);

            var delta = new Dictionary<HumanBodyBones, Quaternion>();
            foreach (var kv in names)
            {
                var (mmd, twist) = kv.Value;
                if (skeleton.Find(mmd) < 0) continue;
                var q = pose.Rotation(mmd);
                if (twist != null && skeleton.Find(twist) >= 0) q = Quaternion.Slerp(q, pose.Rotation(twist), 0.5f);
                delta[kv.Key] = Convert(q);
            }
            // 両目は目の回転へ足す
            if (skeleton.Find("両目") >= 0 && skeleton.Find("頭") >= 0)
            {
                var head = pose.Rotation("頭");
                var both = Quaternion.Inverse(head) * pose.Rotation("両目");
                foreach (var eye in new[] { HumanBodyBones.LeftEye, HumanBodyBones.RightEye })
                    if (delta.ContainsKey(eye)) delta[eye] = Convert(head * both * Quaternion.Inverse(head) * pose.Rotation(names[eye].mmd));
            }

            if (s.limitJoints)
            {
                void Limit(HumanBodyBones bone, HumanBodyBones parent, float degrees)
                {
                    if (!delta.TryGetValue(bone, out var q) || !delta.TryGetValue(parent, out var p)) return;
                    delta[bone] = p * Quaternion.RotateTowards(Quaternion.identity, Quaternion.Inverse(p) * q, degrees);
                }
                var chest = delta.ContainsKey(HumanBodyBones.UpperChest) ? HumanBodyBones.UpperChest : HumanBodyBones.Chest;
                Limit(HumanBodyBones.LeftShoulder, chest, 35);
                Limit(HumanBodyBones.RightShoulder, chest, 35);
                Limit(HumanBodyBones.Neck, chest, 60);
                Limit(HumanBodyBones.Head, HumanBodyBones.Neck, 60);
            }

            // 親から順にワールド回転を置く
            foreach (var bone in delta.Keys.Where(b => rig.Bone(b) != null).OrderBy(b => Depth(rig.Bone(b))))
            {
                var name = bone.ToString();
                var arm = name.EndsWith("Arm") || name.EndsWith("Hand") || name.EndsWith("Proximal") || name.EndsWith("Intermediate") || name.EndsWith("Distal");
                var a = !arm ? Quaternion.identity : name.StartsWith("Left") ? armL : armR;
                rig.Bone(bone).rotation = delta[bone] * a * rest.world[bone];
            }

            // 腰: 左右の脚の付け根の中点を、脚の長さの比で移す
            var scale = rest.leg / Mathf.Max(0.1f, skeleton.LegLength) * Mathf.Max(0.01f, s.motionScale);
            Vector3 SourceOffset(string name) => Convert(pose.Position(name) - skeleton.Rest(name)) * scale;
            var move = (SourceOffset("左足") + SourceOffset("右足")) * 0.5f;
            var root = Vector3.zero;
            if (!s.rootMotion)
            {
                root = SourceOffset("センター");
                root.y = 0;
            }
            var hips = rig.Bone(HumanBodyBones.Hips);
            var upperL = rig.Bone(HumanBodyBones.LeftUpperLeg);
            var upperR = rig.Bone(HumanBodyBones.RightUpperLeg);
            var height = Vector3.up * s.height;
            hips.position += rest.hipMiddle + move - root + height - (upperL.position + upperR.position) * 0.5f;

            var targets = new Vector3[2];
            var excess = 0f;
            for (int side = 0; side < 2; side++)
            {
                if (!pose.footIk[side]) continue;
                var name = side == 0 ? "左足首" : "右足首";
                var offset = SourceOffset(name);
                if (s.footLock) offset = Convert(FootLock.Filter(skeleton, motion, mirror, s.ikMode, side, frame, pose.Position(name) - skeleton.Rest(name))) * scale;
                targets[side] = rest.ankle[side] + offset - root + height;
                if (s.ground) targets[side].y = Mathf.Max(targets[side].y, rest.ankle[side].y + s.height);
                var upper = side == 0 ? upperL : upperR;
                excess = Mathf.Max(excess, Vector3.Distance(upper.position, targets[side]) - rest.leg * 0.9995f);
            }
            // 脚が届かない姿勢では腰を下げて、足が浮かないようにする
            if (excess > 0) hips.position += Vector3.down * Mathf.Min(excess, rest.leg * 0.25f);

            for (int side = 0; side < 2; side++)
            {
                if (!pose.footIk[side]) continue;
                var l = side == 0 ? "左" : "右";
                var upper = side == 0 ? upperL : upperR;
                var lower = rig.Bone(side == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                var foot = rig.Bone(side == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                var footRotation = foot.rotation;
                var toTarget = Convert(pose.Position(l + "足首") - pose.Position(l + "足"));
                var toKnee = Convert(pose.Position(l + "ひざ") - pose.Position(l + "足"));
                var pole = Vector3.ProjectOnPlane(toKnee, toTarget);
                if (pole.sqrMagnitude < 1e-4f) pole = Convert(pose.Rotation(l + "足") * new Vector3(0, 0, -1));
                TwoBone(upper, lower, foot, targets[side], pole);
                foot.rotation = footRotation;
            }

            if (s.armSpread != 0 || s.armAvoid)
                for (int side = 0; side < 2; side++) AdjustArm(rig, rest, side == 0, s);
        }

        static void TwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole)
        {
            var a = Vector3.Distance(upper.position, lower.position);
            var b = Vector3.Distance(lower.position, end.position);
            var to = target - upper.position;
            var length = Mathf.Clamp(to.magnitude, Mathf.Abs(a - b) + 1e-4f, a + b - 1e-5f);
            var direction = to.sqrMagnitude < 1e-10f ? Vector3.down : to.normalized;
            var bend = Vector3.ProjectOnPlane(pole, direction);
            if (bend.sqrMagnitude < 1e-8f) bend = Vector3.ProjectOnPlane(Vector3.forward, direction);
            bend.Normalize();
            var angle = Mathf.Acos(Mathf.Clamp((a * a + length * length - b * b) / (2 * a * length), -1, 1));
            var knee = upper.position + (direction * Mathf.Cos(angle) + bend * Mathf.Sin(angle)) * a;
            upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, knee - upper.position) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, upper.position + direction * length - lower.position) * lower.rotation;
        }

        /// <summary>手首が胴の筒や頭の球に入っていたら、肩を支点に腕ごと外へ回す。</summary>
        static void AdjustArm(AvatarRig rig, Rest rest, bool left, MmdSettings s)
        {
            var upper = rig.Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            var hand = rig.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            var hips = rig.Bone(HumanBodyBones.Hips);
            var head = rig.Bone(HumanBodyBones.Head);
            var neck = rig.Bone(HumanBodyBones.Neck) ?? head;
            if (s.armSpread != 0)
            {
                var forward = hips.rotation * Quaternion.Inverse(rest.world[HumanBodyBones.Hips]) * Vector3.forward;
                upper.rotation = Quaternion.AngleAxis(left ? -s.armSpread : s.armSpread, forward) * upper.rotation;
            }
            if (!s.armAvoid) return;

            var p = hand.position;
            var a = hips.position;
            var axis = neck.position - a;
            var along = Mathf.Clamp01(Vector3.Dot(p - a, axis) / Mathf.Max(1e-6f, axis.sqrMagnitude));
            var center = a + axis * along;
            var radius = rest.torso;
            var headCenter = head.position + Vector3.up * radius * 0.6f;
            if (Vector3.Distance(p, headCenter) < radius) center = headCenter;
            var distance = Vector3.Distance(p, center);
            if (distance >= radius || distance < 1e-4f) return;
            var push = center + (p - center) / distance * radius;
            var shoulder = upper.position;
            upper.rotation = Quaternion.FromToRotation(p - shoulder, push - shoulder) * upper.rotation;
        }
    }

    /// <summary>
    /// 接地している区間を、モーション全体を30fpsで先に調べて決める。区間中は足首を平均位置に固定する。
    /// 結果は時刻だけで決まるので、途中から再生しても同じになる。
    /// </summary>
    static class FootLock
    {
        struct Span { public int start, end; public Vector3 position; }
        static readonly ConditionalWeakTable<VmdMotion, Dictionary<string, List<Span>>> cache = new ConditionalWeakTable<VmdMotion, Dictionary<string, List<Span>>>();
        const float Height = 0.25f, Speed = 0.06f, Blend = 3;   // MMD単位、単位/フレーム、フレーム

        public static Vector3 Filter(MmdSkeleton skeleton, VmdMotion motion, bool mirror, int ikMode, int side, float frame, Vector3 offset)
        {
            var spans = Spans(skeleton, motion, mirror, ikMode, side);
            // 近い区間が2つあるときは重みで混ぜて、切り替わりで飛ばないようにする
            var total = 0f;
            var sum = Vector3.zero;
            foreach (var span in spans)
            {
                if (frame < span.start - Blend || frame > span.end + Blend) continue;
                var w = Mathf.Clamp01(Mathf.Min(frame - (span.start - Blend), span.end + Blend - frame) / Blend);
                sum += span.position * w;
                total += w;
            }
            if (total <= 0) return offset;
            return total >= 1 ? sum / total : sum + offset * (1 - total);
        }

        static List<Span> Spans(MmdSkeleton skeleton, VmdMotion motion, bool mirror, int ikMode, int side)
        {
            var key = skeleton.GetHashCode() + ":" + mirror + ikMode + side;
            var table = cache.GetOrCreateValue(motion);
            if (table.TryGetValue(key, out var spans)) return spans;
            spans = new List<Span>();
            var name = side == 0 ? "左足首" : "右足首";
            var positions = new Vector3[Mathf.Min(motion.lastFrame + 1, 54000)];   // 30分まで
            for (int f = 0; f < positions.Length; f++)
                positions[f] = MmdPose.Evaluate(skeleton, motion, f, mirror, ikMode).Position(name) - skeleton.Rest(name);
            var start = -1;
            for (int f = 0; f <= positions.Length; f++)
            {
                var contact = f < positions.Length && positions[f].y < Height
                    && (f == 0 || (positions[f] - positions[f - 1]).magnitude < Speed)
                    && (start < 0 || (positions[f] - positions[start]).magnitude < Speed * 4);
                if (contact && start < 0) start = f;
                else if (!contact && start >= 0)
                {
                    if (f - start >= 4)
                    {
                        var sum = Vector3.zero;
                        for (int i = start; i < f; i++) sum += positions[i];
                        spans.Add(new Span { start = start, end = f - 1, position = sum / (f - start) });
                    }
                    start = -1;
                }
            }
            table[key] = spans;
            return spans;
        }
    }
}

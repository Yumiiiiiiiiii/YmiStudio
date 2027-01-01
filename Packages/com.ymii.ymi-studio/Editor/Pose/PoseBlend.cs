using System.Collections.Generic;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>解いた姿勢の控え。ボーン回転で保持するので、IKの指定が違う姿勢どうしも混ぜられる。</summary>
    public sealed class BoneSnapshot
    {
        public readonly Quaternion[] rotations = new Quaternion[(int)HumanBodyBones.LastBone];
        public Vector3 hips, rootPosition, rootScale, footLeft, footRight;
        public Quaternion rootRotation, footLeftRotation, footRightRotation;

        public static BoneSnapshot Take(AvatarRig rig)
        {
            var s = new BoneSnapshot();
            for (int i = 0; i < s.rotations.Length; i++)
            {
                var t = rig.Bone((HumanBodyBones)i);
                if (t != null) s.rotations[i] = t.localRotation;
            }
            var hips = rig.Bone(HumanBodyBones.Hips);
            s.hips = hips.localPosition;
            var root = rig.Root.transform;
            s.rootPosition = root.position; s.rootRotation = root.rotation; s.rootScale = root.localScale;
            var l = rig.Bone(HumanBodyBones.LeftFoot); var r = rig.Bone(HumanBodyBones.RightFoot);
            s.footLeft = l.position; s.footRight = r.position;
            s.footLeftRotation = l.rotation; s.footRightRotation = r.rotation;
            return s;
        }

        /// <summary>a→b を w で混ぜて rig に書く。足は滑らないように脚IKで合わせ直す。</summary>
        public static void Blend(AvatarRig rig, BoneSnapshot a, BoneSnapshot b, float w, bool footLock, System.Func<HumanBodyBones, float> perBone = null)
        {
            var root = rig.Root.transform;
            root.SetPositionAndRotation(Vector3.Lerp(a.rootPosition, b.rootPosition, w), Quaternion.Slerp(a.rootRotation, b.rootRotation, w));
            root.localScale = Vector3.Lerp(a.rootScale, b.rootScale, w);
            for (int i = 0; i < a.rotations.Length; i++)
            {
                var t = rig.Bone((HumanBodyBones)i);
                if (t != null) t.localRotation = Quaternion.Slerp(a.rotations[i], b.rotations[i], perBone?.Invoke((HumanBodyBones)i) ?? w);
            }
            rig.Bone(HumanBodyBones.Hips).localPosition = Vector3.Lerp(a.hips, b.hips, w);
            if (!footLock) return;
            Plant(rig, false, a.footLeft, b.footLeft, a.footLeftRotation, b.footLeftRotation, w);
            Plant(rig, true, a.footRight, b.footRight, a.footRightRotation, b.footRightRotation, w);
        }

        static void Plant(AvatarRig rig, bool right, Vector3 a, Vector3 b, Quaternion ra, Quaternion rb, float w)
        {
            var move = new Vector2(b.x - a.x, b.z - a.z).magnitude;
            Vector3 target;
            // 動かない足は固定。少しだけ動く足は途中で小さく踏み直し、大きく動く足は一歩として持ち上げる
            if (move < 0.005f) target = Vector3.Lerp(a, b, w);
            else if (move < 0.04f)
            {
                var step = Mathf.SmoothStep(0, 1, (w - 0.25f) * 2);
                target = Vector3.Lerp(a, b, step) + Vector3.up * (Mathf.Sin(Mathf.PI * step) * 0.012f);
            }
            else target = Vector3.Lerp(a, b, w) + Vector3.up * (Mathf.Sin(Mathf.PI * w) * Mathf.Min(0.06f, move * 0.3f));
            PoseSolver.ReachLeg(rig, right, target, Quaternion.Slerp(ra, rb, w));
        }
    }

    public static partial class PoseSolver
    {
        /// <summary>足首を指定位置へ。膝は今の曲がる向きを保つ。</summary>
        public static void ReachLeg(AvatarRig rig, bool right, Vector3 ankle, Quaternion footRotation)
        {
            var upper = rig.Bone(right ? HumanBodyBones.RightUpperLeg : HumanBodyBones.LeftUpperLeg);
            var lower = rig.Bone(right ? HumanBodyBones.RightLowerLeg : HumanBodyBones.LeftLowerLeg);
            var foot = rig.Bone(right ? HumanBodyBones.RightFoot : HumanBodyBones.LeftFoot);
            if (upper == null || lower == null || foot == null) return;
            var axis = foot.position - upper.position;
            var pole = Vector3.ProjectOnPlane(lower.position - upper.position, axis);
            if (pole.sqrMagnitude < 1e-5f) pole = Vector3.ProjectOnPlane(rig.Root.transform.forward, axis);
            var limb = new Limb { root = upper, mid = lower, end = foot, bendLocal = Quaternion.Inverse(upper.rotation) * -pole.normalized };
            Solve(limb, ankle, pole.normalized);
            foot.rotation = footRotation;
        }
    }
}

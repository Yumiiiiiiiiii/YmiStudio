using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public static class PhotoColliders
    {
        /// <summary>体型から撮影専用のコライダーを作る。元のアバターのコライダーとは別に持つ。</summary>
        public static List<PhotoCollider> Generate(AvatarRig rig)
        {
            var list = new List<PhotoCollider>();
            var h = rig.Height;
            var inverse = Quaternion.Inverse(rig.Root.transform.rotation);
            void Sphere(HumanBodyBones bone, Vector3 offset, float radius)
            {
                if (rig.Bone(bone) != null) list.Add(new PhotoCollider { bone = (int)bone, shape = 0, position = offset * h, radius = radius * h });
            }
            void Capsule(HumanBodyBones from, HumanBodyBones to, float radius)
            {
                var a = rig.Bone(from); var b = rig.Bone(to);
                if (a == null || b == null) return;
                var span = inverse * (b.position - a.position);
                list.Add(new PhotoCollider
                {
                    bone = (int)from, shape = 1, position = span * 0.5f, radius = radius * h, height = span.magnitude + radius * h * 2,
                    euler = Quaternion.FromToRotation(Vector3.up, span.normalized).eulerAngles,
                });
            }
            Sphere(HumanBodyBones.Head, new Vector3(0, 0.055f, 0.005f), 0.062f);
            Capsule(HumanBodyBones.Chest, HumanBodyBones.Neck, 0.055f);
            Capsule(HumanBodyBones.Hips, HumanBodyBones.Chest, 0.058f);
            Capsule(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.022f);
            Capsule(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 0.022f);
            Capsule(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.018f);
            Capsule(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.018f);
            Capsule(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 0.038f);
            Capsule(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.038f);
            list.Add(new PhotoCollider { bone = -1, shape = 2 });
            return list;
        }

        /// <summary>現在の姿勢に合わせたワールド形状。</summary>
        public static List<PhysSim.Shape> Shapes(AvatarRig rig, PhysicsState state)
        {
            var shapes = new List<PhysSim.Shape>();
            var frame = rig.Root.transform.rotation;
            for (int i = 0; i < state.colliders.Count; i++)
            {
                var c = state.colliders[i];
                if (!c.enabled) continue;
                var bone = c.bone >= 0 ? rig.Bone((HumanBodyBones)c.bone) : null;
                if (c.bone >= 0 && bone == null) continue;
                var center = (bone != null ? bone.position : rig.Root.transform.position) + frame * c.position;
                var rotation = frame * Quaternion.Euler(c.euler);
                var axis = rotation * Vector3.up;
                var half = c.shape == 1 ? Mathf.Max(0, c.height * 0.5f - c.radius) : 0;
                shapes.Add(c.shape == 2
                    ? new PhysSim.Shape { type = 2, a = center, b = axis, id = "photo" + i }
                    : new PhysSim.Shape { type = c.shape, a = center - axis * half, b = center + axis * half, radius = c.radius, inside = c.inside, id = "photo" + i });
            }
            return shapes;
        }

        /// <summary>揺れ物のボーンが体の形状へ埋まっている数をチェーンごとに返す。</summary>
        public static List<(string chain, int bones, float depth)> Penetrations(AvatarRig rig)
        {
            var body = Shapes(rig, new PhysicsState { colliders = Generate(rig) });
            var result = new List<(string, int, float)>();
            foreach (var chain in rig.Physics)
            {
                int count = 0; float deepest = 0;
                for (int i = 0; i < chain.bones.Count; i++)
                {
                    // 根元は体の内側から生えているので数えない
                    if (chain.bones[i] == null || chain.ratios[i] < 0.34f) continue;
                    foreach (var s in body)
                    {
                        var p = chain.bones[i].position;
                        if (PhysSim.Push(s, ref p, 0)) { count++; deepest = Mathf.Max(deepest, Vector3.Distance(p, chain.bones[i].position)); break; }
                    }
                }
                if (count > 0 && deepest > 0.008f) result.Add((chain.root.name, count, deepest));
            }
            return result.OrderByDescending(x => x.Item3).ToList();
        }
    }
}

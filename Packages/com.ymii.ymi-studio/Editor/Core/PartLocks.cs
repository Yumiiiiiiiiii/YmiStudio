using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    [Serializable] public class LockedBone { public int bone; public Quaternion rotation; public Vector3 position; }

    /// <summary>部位ごとの固定。固定した時の状態を覚え、ポーズ・2人ポーズ・視線・EXメニューの反映より後に書き戻す。</summary>
    public static class PartLocks
    {
        public static readonly (string id, string name)[] Parts =
        {
            ("all", "全身"), ("upper", "上半身"), ("lower", "下半身"), ("head", "頭"), ("neck", "首"),
            ("armL", "左腕"), ("armR", "右腕"), ("handL", "左手"), ("handR", "右手"), ("fingers", "指"),
            ("face", "顔"), ("eyes", "目"), ("mouth", "口"), ("outfit", "衣装の表示"),
        };

        static readonly Regex Mouth = new Regex("mouth|tongue|teeth|lip|^vrc\\.v_|口|舌|歯|^[あいうえお]$", RegexOptions.IgnoreCase);
        static readonly Regex Eyes = new Regex("eye|blink|wink|pupil|iris|目|瞳|まばたき|ウィンク", RegexOptions.IgnoreCase);

        static IEnumerable<int> Bones(string part)
        {
            for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
                if (Covers(part, (HumanBodyBones)i)) yield return i;
        }

        static bool Covers(string part, HumanBodyBones b)
        {
            var name = b.ToString();
            var finger = b >= HumanBodyBones.LeftThumbProximal && b <= HumanBodyBones.RightLittleDistal;
            var left = name.StartsWith("Left");
            var lower = b == HumanBodyBones.Hips || name.EndsWith("Leg") || name.EndsWith("Foot") || name.EndsWith("Toes");
            var arm = name.EndsWith("Shoulder") || name.EndsWith("Arm");
            var hand = finger || name.EndsWith("Hand");
            switch (part)
            {
                case "all": return true;
                case "lower": return lower;
                case "upper": return !lower;
                case "head": return b == HumanBodyBones.Head;
                case "neck": return b == HumanBodyBones.Neck;
                case "armL": return left && arm;
                case "armR": return !left && arm;
                case "handL": return left && hand;
                case "handR": return !left && hand;
                case "fingers": return finger;
                case "eyes": return b == HumanBodyBones.LeftEye || b == HumanBodyBones.RightEye;
                default: return false;
            }
        }

        static bool CoversShape(string part, string shape)
        {
            switch (part)
            {
                case "all": case "face": return true;
                case "mouth": return Mouth.IsMatch(shape);
                case "eyes": return !Mouth.IsMatch(shape) && Eyes.IsMatch(shape);
                default: return false;
            }
        }

        static IEnumerable<SkinnedMeshRenderer> Faces(AvatarRig rig) =>
            rig.Face != null ? new[] { rig.Face } : Enumerable.Empty<SkinnedMeshRenderer>();

        /// <summary>固定の切り替え。固定するときは rig の今の状態を覚える。</summary>
        public static void Set(AvatarRig rig, ActorState actor, string part, bool on)
        {
            actor.locks.Remove(part);
            if (on) actor.locks.Add(part);

            // 他の固定が持っている分は、その値を残す
            var bones = actor.locks.SelectMany(Bones).Distinct().ToList();
            actor.lockedBones.RemoveAll(b => !bones.Contains(b.bone));
            foreach (var i in bones)
            {
                if (actor.lockedBones.Any(b => b.bone == i)) continue;
                var t = rig.Bone((HumanBodyBones)i);
                if (t != null) actor.lockedBones.Add(new LockedBone { bone = i, rotation = t.localRotation, position = t.localPosition });
            }

            bool Held(string shape) => actor.locks.Any(l => CoversShape(l, shape));
            actor.lockedShapes.RemoveAll(s => !Held(s.shape));
            foreach (var r in Faces(rig))
                for (int i = 0; i < r.sharedMesh.blendShapeCount; i++)
                {
                    var shape = r.sharedMesh.GetBlendShapeName(i);
                    if (!Held(shape) || actor.lockedShapes.Any(s => s.renderer == r.name && s.shape == shape)) continue;
                    actor.lockedShapes.Add(new ShapeOverride { renderer = r.name, shape = shape, value = r.GetBlendShapeWeight(i) });
                }

            if (part != "outfit") return;
            actor.lockedShown.Clear();
            actor.lockedHidden.Clear();
            if (!on) return;
            foreach (var r in rig.Root.GetComponentsInChildren<Renderer>(true))
                (r.enabled ? actor.lockedShown : actor.lockedHidden).Add(Path(rig, r));
        }

        public static void Apply(AvatarRig rig, ActorState actor)
        {
            foreach (var b in actor.lockedBones)
            {
                var t = rig.Bone((HumanBodyBones)b.bone);
                if (t == null) continue;
                t.localRotation = b.rotation;
                if (b.bone == (int)HumanBodyBones.Hips) t.localPosition = b.position;
            }
            foreach (var s in actor.lockedShapes)
                foreach (var r in Faces(rig))
                {
                    if (r.name != s.renderer) continue;
                    var i = r.sharedMesh.GetBlendShapeIndex(s.shape);
                    if (i >= 0) r.SetBlendShapeWeight(i, s.value);
                }
        }

        /// <summary>同じ名前の部品を取り違えないように、階層と兄弟の順番で区別する。</summary>
        static string Path(AvatarRig rig, Renderer r)
        {
            var path = "";
            for (var t = r.transform; t != null && t != rig.Root.transform; t = t.parent) path = t.name + ":" + t.GetSiblingIndex() + "/" + path;
            return path;
        }

        public static bool? Visible(ActorState actor, AvatarRig rig, Renderer r)
        {
            if (actor.lockedShown.Count == 0 && actor.lockedHidden.Count == 0) return null;
            var path = Path(rig, r);
            return actor.lockedShown.Contains(path) ? true : actor.lockedHidden.Contains(path) ? false : (bool?)null;
        }

        public static bool ArmLocked(ActorState actor, bool right) =>
            actor.lockedBones.Any(b => b.bone == (int)(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm));

        /// <summary>別のアバターに持ち越せない調整を消す。</summary>
        public static void ForgetAvatar(ActorState a)
        {
            a.locks.Clear(); a.lockedBones.Clear(); a.lockedShapes.Clear(); a.lockedShown.Clear(); a.lockedHidden.Clear();
            a.exHidden.Clear(); a.exShown.Clear(); a.exParams.Clear(); a.exFavorites.Clear(); a.exRecent.Clear();
        }
    }
}

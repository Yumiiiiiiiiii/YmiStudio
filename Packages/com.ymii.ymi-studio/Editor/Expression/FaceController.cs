using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public static class FaceController
    {
        public static HashSet<string> ShapeNames(AvatarRig rig)
        {
            var set = new HashSet<string>();
            var mesh = rig.Face != null ? rig.Face.sharedMesh : null;
            if (mesh != null)
                for (int i = 0; i < mesh.blendShapeCount; i++) set.Add(mesh.GetBlendShapeName(i));
            return set;
        }

        /// <summary>表情を (BlendShape名, 重み) に解決する。見つからないスロットは無視する。</summary>
        public static Dictionary<string, float> Resolve(ExpressionDef def, ICollection<string> shapes, float strength = 1f)
        {
            var slots = def.slots.ToList();
            // まぶたを閉じる系の合計が100%を超えると破綻するので按分する
            var lid = slots.Where(s => ExpressionSlots.LidClosing.Contains(s.slot)).Sum(s => s.weight);
            var winkL = slots.Where(s => s.slot == "blinkL").Sum(s => s.weight);
            var winkR = slots.Where(s => s.slot == "blinkR").Sum(s => s.weight);
            var total = lid + Mathf.Max(winkL, winkR);
            var lidScale = total > 100f ? 100f / total : 1f;

            var result = new Dictionary<string, float>();
            foreach (var (slot, weight) in slots)
            {
                var name = ExpressionSlots.Resolve(slot, shapes);
                if (name == null) continue;
                var w = weight * strength * ExpressionSlots.Scale(slot, name);
                if (ExpressionSlots.LidClosing.Contains(slot)) w *= lidScale;
                result[name] = Mathf.Max(result.TryGetValue(name, out var old) ? old : 0, w);
            }
            return result;
        }

        public static void Apply(AvatarRig rig, ActorState actor)
        {
            rig.ResetShapes();
            var face = rig.Face;
            if (face == null || face.sharedMesh == null) return;

            // MMDの表情があるモーションでは、選んでいる表情を重ねない
            var mmd = actor.poseId == Mmd.MmdPlayer.PoseId && !string.IsNullOrEmpty(actor.clipPath) && Mmd.MmdPlayer.HasMorphs(actor.clipPath, actor.mmd);
            if (mmd) Mmd.MmdPlayer.Face(rig, actor);
            else if (actor.expressionId.StartsWith("clip:"))
                ApplyClip(rig, actor.expressionId.Substring(5), actor.expressionWeight);
            else if (actor.expressionId != "custom")
                foreach (var kv in Resolve(ExpressionLibrary.Get(actor.expressionId), ShapeNames(rig), actor.expressionWeight))
                    Set(face, kv.Key, kv.Value);

            foreach (var o in actor.shapes)
            {
                var r = rig.Renderers.FirstOrDefault(x => x.name == o.renderer);
                if (r != null) Set(r, o.shape, o.value);
            }
        }

        static void Set(SkinnedMeshRenderer r, string shape, float value)
        {
            var i = r.sharedMesh.GetBlendShapeIndex(shape);
            if (i >= 0) r.SetBlendShapeWeight(i, value);
        }

        static void ApplyClip(AvatarRig rig, string path, float strength)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null) return;
            foreach (var (shape, value) in ReadClip(clip))
            {
                var i = rig.Face.sharedMesh.GetBlendShapeIndex(shape);
                if (i < 0) continue;
                var rest = rig.Face.GetBlendShapeWeight(i);
                rig.Face.SetBlendShapeWeight(i, Mathf.Lerp(rest, value, strength));
            }
        }

        static IEnumerable<(string, float)> ReadClip(AnimationClip clip)
        {
            foreach (var binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (binding.type != typeof(SkinnedMeshRenderer) || !binding.propertyName.StartsWith("blendShape.")) continue;
                var curve = AnimationUtility.GetEditorCurve(clip, binding);
                if (curve == null || curve.length == 0) continue;
                yield return (binding.propertyName.Substring("blendShape.".Length), curve.keys[curve.length - 1].value);
            }
        }

        /// <summary>アバターのControllerに含まれる、顔を動かすAnimationClip。</summary>
        public static List<AnimationClip> AvatarExpressions(AvatarRig rig)
        {
            var list = new List<AnimationClip>();
            if (rig.Face == null) return list;
            var names = ShapeNames(rig);
            foreach (var controller in rig.Controllers.All)
                foreach (var clip in controller.animationClips)
                {
                    if (clip == null || list.Contains(clip)) continue;
                    if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(clip)) || AssetDatabase.IsSubAsset(clip)) continue;
                    var values = ReadClip(clip).Where(v => names.Contains(v.Item1) && !v.Item1.StartsWith("vrc.")).ToList();
                    // 全シェイプを0にするだけのクリップや、まばたき単体は除く
                    if (values.Count(v => v.Item2 > 5f) > 0) list.Add(clip);
                }
            return list;
        }

        /// <summary>現在の顔の状態をAnimationClipとして保存する。</summary>
        public static void SaveClip(AvatarRig rig, string assetPath)
        {
            var clip = new AnimationClip();
            var mesh = rig.Face.sharedMesh;
            var path = AnimationUtility.CalculateTransformPath(rig.Face.transform, rig.Animator.transform);
            for (int i = 0; i < mesh.blendShapeCount; i++)
            {
                var name = mesh.GetBlendShapeName(i);
                var value = rig.Face.GetBlendShapeWeight(i);
                if (value <= 0 && rig.RestShape(rig.Face, name) <= 0) continue;
                clip.SetCurve(path, typeof(SkinnedMeshRenderer), "blendShape." + name, AnimationCurve.Constant(0, 1f / 60, value));
            }
            AssetDatabase.CreateAsset(clip, assetPath);
        }
    }
}

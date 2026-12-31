using System.Collections.Generic;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>Animatorをどこまで撮影側へ写すか。</summary>
    public enum RuntimeMode { Hybrid, VRChat, Photo }

    /// <summary>
    /// エミュレーターで動いている実体の見た目を、撮影用の複製へ写す。
    /// 撮影用の複製にはAnimatorを一切動かさないので、ポーズや揺れ物と取り合いにならない。
    /// </summary>
    public sealed class AppearanceMirror
    {
        readonly Av3Runtime runtime;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        public AppearanceMirror(Av3Runtime runtime) { this.runtime = runtime; }

        Transform LiveOf(AvatarRig rig, Transform clone) =>
            rig.Origin.TryGetValue(clone, out var template) && template != null && runtime.Map.TryGetValue(template, out var live) ? live : null;

        /// <summary>撮影ポーズと表情を適用した後に呼ぶ。visible には実体側の表示状態が入る。</summary>
        public void Apply(AvatarRig rig, RuntimeMode mode, Dictionary<Renderer, bool> visible)
        {
            if (runtime.Live == null) return;
            var humanoid = new HashSet<Transform>();
            for (var b = HumanBodyBones.Hips; b < HumanBodyBones.LastBone; b++)
            {
                var t = rig.Animator.GetBoneTransform(b);
                if (t != null) humanoid.Add(t);
            }
            var physics = new HashSet<Transform>();
            foreach (var chain in rig.Physics) physics.UnionWith(chain.bones);

            foreach (var clone in rig.Origin.Keys)
            {
                if (clone == null) continue;
                var live = LiveOf(rig, clone);
                if (live == null) continue;
                var renderer = clone.GetComponent<Renderer>();
                var source = live.GetComponent<Renderer>();
                if (renderer != null && source != null)
                {
                    // エミュレーターが変える影の投げ方やレイヤーは写さない
                    visible[renderer] = source.enabled && live.gameObject.activeInHierarchy;
                    if (visible[renderer]) for (var t = clone; t != null && t != rig.Root.transform; t = t.parent) t.gameObject.SetActive(true);
                    renderer.sharedMaterials = source.sharedMaterials;
                    source.GetPropertyBlock(block);
                    renderer.SetPropertyBlock(block.isEmpty ? null : block);
                    for (int i = 0; i < source.sharedMaterials.Length; i++)
                    {
                        source.GetPropertyBlock(block, i);
                        renderer.SetPropertyBlock(block.isEmpty ? null : block, i);
                    }
                    if (mode != RuntimeMode.Photo && renderer is SkinnedMeshRenderer a && source is SkinnedMeshRenderer s && a.sharedMesh != null && s.sharedMesh != null)
                    {
                        var count = Mathf.Min(a.sharedMesh.blendShapeCount, s.sharedMesh.blendShapeCount);
                        for (int i = 0; i < count; i++)
                        {
                            // Hybridでは撮影側の表情が動かしたシェイプを優先する
                            var posed = !Mathf.Approximately(a.GetBlendShapeWeight(i), rig.Rest(a, i));
                            if (mode == RuntimeMode.VRChat || !posed) a.SetBlendShapeWeight(i, s.GetBlendShapeWeight(i));
                        }
                    }
                }
                if (mode == RuntimeMode.Photo || physics.Contains(clone) || clone == rig.Animator.transform) continue;
                if (humanoid.Contains(clone))
                {
                    if (mode == RuntimeMode.VRChat) clone.localRotation = live.localRotation;
                }
                else if (renderer == null || !(renderer is SkinnedMeshRenderer))
                {
                    // サイズ調整や小物の出し入れなど、骨格以外の動き
                    clone.localScale = live.localScale;
                }
            }
        }

        /// <summary>見た目が変わったかを調べるための要約値。</summary>
        public int Signature()
        {
            if (runtime.Live == null) return 0;
            unchecked
            {
                var hash = 17;
                foreach (var r in runtime.Live.GetComponentsInChildren<Renderer>(true))
                {
                    hash = hash * 31 + (r.enabled && r.gameObject.activeInHierarchy ? 1 : 2);
                    foreach (var m in r.sharedMaterials) hash = hash * 31 + (m != null ? m.GetInstanceID() : 0);
                    if (r is SkinnedMeshRenderer s && s.sharedMesh != null)
                        for (int i = 0; i < s.sharedMesh.blendShapeCount; i++) hash = hash * 31 + Mathf.RoundToInt(s.GetBlendShapeWeight(i) * 10);
                }
                foreach (var p in runtime.Parameters) hash = hash * 31 + runtime.Get(p.name).GetHashCode();
                return hash;
            }
        }
    }
}

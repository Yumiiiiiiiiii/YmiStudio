using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ymi.PhotoStudio
{
    public sealed partial class StudioSession
    {
        Material composite, noCaster;
        readonly Dictionary<Material, Material> masks = new Dictionary<Material, Material>();
        readonly Dictionary<Material, Material> silent = new Dictionary<Material, Material>();

        Func<Part, bool> globalOff;
        Action castRestore;

        void ResetShadowResources()
        {
            composite = null;
            blackout = null;
            masks.Clear();
            silent.Clear();
        }

        /// <summary>影を落とさない複製(深度や見た目には使わず、影の代理レンダラー専用)。</summary>
        Material Silent(Material m)
        {
            if (!silent.TryGetValue(m, out var s) || s == null)
            {
                s = stage.Own(new Material(m));
                s.SetShaderPassEnabled("ShadowCaster", false);
                silent[m] = s;
            }
            return s;
        }

        /// <summary>
        /// 指定の部位が影を落とさない状態を一時的に作る。一部のスロットだけを外すときは、
        /// 本体の影を切って「影専用の代理」を置く。戻り値を呼ぶと元に戻る。
        /// </summary>
        Action SuppressCasters(Func<Part, bool> off)
        {
            var undo = new List<Action>();
            foreach (var list in parts)
                foreach (var group in list.GroupBy(p => p.renderer))
                {
                    var renderer = group.Key;
                    if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                    var removed = group.Where(off).ToList();
                    if (removed.Count == 0 || renderer.shadowCastingMode == ShadowCastingMode.Off) continue;
                    var before = renderer.shadowCastingMode;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    undo.Add(() => renderer.shadowCastingMode = before);
                    var materials = renderer.sharedMaterials;
                    if (removed.Count >= materials.Count(m => m != null)) continue;
                    foreach (var p in removed) materials[p.slot] = Silent(materials[p.slot]);
                    var proxy = Proxy(renderer, materials);
                    if (proxy != null) undo.Add(() => UnityEngine.Object.DestroyImmediate(proxy));
                }
            return () => { for (int i = undo.Count - 1; i >= 0; i--) undo[i](); };
        }

        GameObject Proxy(Renderer source, Material[] materials)
        {
            var go = stage.NewObject("shadowProxy", source.transform);
            Renderer copy;
            if (source is SkinnedMeshRenderer s)
            {
                var p = go.AddComponent<SkinnedMeshRenderer>();
                p.sharedMesh = s.sharedMesh;
                p.bones = s.bones;
                p.rootBone = s.rootBone;
                p.localBounds = s.localBounds;
                p.updateWhenOffscreen = true;
                p.forceMatrixRecalculationPerRender = true;
                for (int i = 0; i < s.sharedMesh.blendShapeCount; i++) p.SetBlendShapeWeight(i, s.GetBlendShapeWeight(i));
                copy = p;
            }
            else
            {
                var filter = source.GetComponent<MeshFilter>();
                if (filter == null) { UnityEngine.Object.DestroyImmediate(go); return null; }
                go.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                copy = go.AddComponent<MeshRenderer>();
            }
            copy.sharedMaterials = materials;
            copy.lightProbeUsage = LightProbeUsage.Off;
            copy.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            return go;
        }

        Material MaskFor(Material m, bool white, bool discard)
        {
            if (!masks.TryGetValue(m, out var mask) || mask == null)
            {
                mask = stage.Own(new Material(Shader.Find("Hidden/YmiPhotoStudio/Mask")));
                if (m.HasProperty("_MainTex"))
                {
                    mask.SetTexture("_MainTex", m.GetTexture("_MainTex"));
                    mask.SetTextureScale("_MainTex", m.GetTextureScale("_MainTex"));
                    mask.SetTextureOffset("_MainTex", m.GetTextureOffset("_MainTex"));
                }
                var opaque = m.renderQueue < 2450;
                mask.SetFloat("_Cutoff", opaque ? 0f : m.renderQueue >= 3000 ? 0.5f : m.HasProperty("_Cutoff") ? m.GetFloat("_Cutoff") : 0.5f);
                if (m.HasProperty("_Cull")) mask.SetFloat("_Cull", m.GetFloat("_Cull"));
                masks[m] = mask;
            }
            // 共有すると値が上書きされるため、白黒ごとに別の複製を使う
            var key = mask;
            if (!masks.TryGetValue(key, out var lit) || lit == null) { lit = stage.Own(new Material(mask)); lit.SetFloat("_Mask", 1); masks[key] = lit; }
            if (discard)
            {
                var skip = stage.Own(new Material(mask)); skip.SetFloat("_Cutoff", 2); return skip;
            }
            return white ? lit : mask;
        }

        Material blackout;

        /// <summary>見えている部位のうち selected を白にした画像。他の部位や小物は黒い遮蔽物にする。</summary>
        RenderTexture Mask(int w, int h, Func<Part, bool> selected)
        {
            var saved = new List<(Renderer r, Material[] m)>();
            var temporary = new List<Material>();
            var others = new List<Renderer>();
            try
            {
                foreach (var list in parts)
                    foreach (var group in list.GroupBy(p => p.renderer))
                    {
                        var materials = group.Key.sharedMaterials;
                        saved.Add((group.Key, (Material[])materials.Clone()));
                        foreach (var p in group)
                        {
                            var discard = p.category == PartCategory.HairShadow;
                            var mat = MaskFor(p.original, selected(p), discard);
                            if (discard) temporary.Add(mat);
                            materials[p.slot] = mat;
                        }
                        group.Key.sharedMaterials = materials;
                    }
                foreach (var rig in Rigs)
                    foreach (var r in rig.Root.GetComponentsInChildren<Renderer>(true))
                        if (r.enabled && !(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) { r.enabled = false; others.Add(r); }
                var hideBackground = backgroundRoot != null && backgroundRoot.gameObject.activeSelf;
                if (hideBackground) backgroundRoot.gameObject.SetActive(false);
                if (propRoot != null)
                {
                    if (blackout == null) { blackout = stage.Own(new Material(Shader.Find("Hidden/YmiPhotoStudio/Mask"))); blackout.SetFloat("_Cutoff", 0); blackout.SetFloat("_Cull", 0); }
                    foreach (var r in propRoot.GetComponentsInChildren<Renderer>())
                        if (r is MeshRenderer || r is SkinnedMeshRenderer)
                        {
                            saved.Add((r, r.sharedMaterials));
                            r.sharedMaterials = Enumerable.Repeat(blackout, r.sharedMaterials.Length).ToArray();
                        }
                        else if (r.enabled) { r.enabled = false; others.Add(r); }
                }
                try { return Resolved1(w, h, 1, Color.black); }
                finally
                {
                    if (hideBackground) backgroundRoot.gameObject.SetActive(true);
                }
            }
            finally
            {
                foreach (var (r, m) in saved) r.sharedMaterials = m;
                foreach (var m in temporary) stage.Release(m);
                foreach (var r in others) r.enabled = true;
            }
        }

        RenderTexture Resolved1(int w, int h, int msaa, Color clear)
        {
            var scene = Scene(w, h, msaa, clear, null);
            var resolved = Temp(w, h);
            Graphics.Blit(scene, resolved);
            RenderTexture.ReleaseTemporary(scene);
            return resolved;
        }

        bool HasFaceLight
        {
            get
            {
                var f = State.face;
                return f.brightness != 0 || f.eyes != 0 || f.cheeks != 0 || f.nose != 0 || f.chin != 0 || f.temperature != 0 || f.fill != 0;
            }
        }

        /// <summary>影の除外ルールと顔の明るさを重ねる。scene は置き換えて返す。</summary>
        RenderTexture Layered(RenderTexture scene, int w, int h, int msaa, Color clear)
        {
            if (ShowOriginalLook || parts.Count == 0) return scene;
            var rules = State.shadow.rules.Where(r => r.enabled && r.receivers != 0 && r.casters != 0).ToList();
            var bangs = Mathf.Clamp01(State.face.bangs);
            if (rules.Count == 0 && bangs <= 0) return scene;
            if (composite == null) composite = stage.Own(new Material(Shader.Find("Hidden/YmiPhotoStudio/Composite")));

            // 受け手の分類ごとに落とし手を合算し、同じ組み合わせをまとめる(受け手が重なるルールが打ち消し合わないように)
            var categories = Enumerable.Range(0, PartNames.All.Length).Select(i => (PartCategory)i).ToArray();
            int CastersOf(PartCategory c) => rules.Where(r => (r.receivers & PartNames.Bit(c)) != 0).Aggregate(0, (bits, r) => bits | r.casters);
            var passes = categories.GroupBy(CastersOf).Where(g => g.Key != 0)
                .Select(g => (casters: g.Key, receivers: g.Aggregate(0, (bits, c) => bits | PartNames.Bit(c)), weight: 1f)).ToList();
            // 前髪の影の軽減は強さ(0〜1)の分だけ重ねる
            if (bangs > 0)
                passes.AddRange(categories.Where(c => (PartNames.FaceGroup & PartNames.Bit(c)) != 0).GroupBy(c => CastersOf(c) | PartNames.Hair)
                    .Select(g => (casters: g.Key, receivers: g.Aggregate(0, (bits, c) => bits | PartNames.Bit(c)), weight: bangs)));

            foreach (var (casters, receivers, weight) in passes)
            {
                RenderTexture variant;
                // 全体の「影を落とさない」設定も保ったまま、このルールの落とし手を外す
                castRestore?.Invoke();
                castRestore = null;
                var off = globalOff;
                var restore = SuppressCasters(p => (casters & PartNames.Bit(p.category)) != 0 || (off != null && off(p)));
                try { variant = Resolved1(w, h, msaa, clear); }
                finally
                {
                    restore();
                    if (off != null) castRestore = SuppressCasters(off);
                }
                var mask = Mask(w, h, p => (receivers & PartNames.Bit(p.category)) != 0);
                var next = Temp(w, h);
                composite.SetTexture("_Other", variant);
                composite.SetTexture("_Mask", mask);
                composite.SetFloat("_Weight", weight);
                Graphics.Blit(scene, next, composite, 0);
                RenderTexture.ReleaseTemporary(variant);
                RenderTexture.ReleaseTemporary(mask);
                RenderTexture.ReleaseTemporary(scene);
                scene = next;
            }
            return scene;
        }

        /// <summary>顔の範囲だけの明るさと色。scene は置き換えて返す。</summary>
        RenderTexture FaceLight(RenderTexture scene, int w, int h)
        {
            if (!ShowOriginalLook && HasFaceLight && Rigs.Count > 0 && parts.Count >= Rigs.Count)
            {
                if (composite == null) composite = stage.Own(new Material(Shader.Find("Hidden/YmiPhotoStudio/Composite")));
                for (int i = 0; i < Rigs.Count; i++)
                {
                    var index = i;
                    var mine = new HashSet<Part>(parts[index]);
                    var mask = Mask(w, h, p => mine.Contains(p) && (PartNames.FaceGroup & PartNames.Bit(p.category)) != 0);
                    SetFaceUniforms(Rigs[index]);
                    composite.SetTexture("_Mask", mask);
                    var next = Temp(w, h);
                    Graphics.Blit(scene, next, composite, 1);
                    RenderTexture.ReleaseTemporary(mask);
                    RenderTexture.ReleaseTemporary(scene);
                    scene = next;
                }
            }
            return scene;
        }

        void SetFaceUniforms(AvatarRig rig)
        {
            var f = State.face;
            var head = rig.Bone(HumanBodyBones.Head);
            var delta = head.rotation * Quaternion.Inverse(rig.HeadRest);
            var unit = rig.HeadUnit;
            var left = rig.Bone(HumanBodyBones.LeftEye);
            var right = rig.Bone(HumanBodyBones.RightEye);
            var mid = left != null && right != null ? (left.position + right.position) * 0.5f : head.position + delta * new Vector3(0, unit * 0.35f, unit * 0.3f);
            var centers = new Vector4[6];
            var gains = new[] { f.eyes, f.eyes, f.cheeks, f.cheeks, f.nose, f.chin };
            var offsets = new[]
            {
                new Vector3(-0.17f, 0, 0.1f), new Vector3(0.17f, 0, 0.1f), new Vector3(-0.22f, -0.22f, 0.1f),
                new Vector3(0.22f, -0.22f, 0.1f), new Vector3(0, -0.18f, 0.2f), new Vector3(0, -0.52f, 0.08f),
            };
            var sizes = new[] { 0.14f, 0.14f, 0.15f, 0.15f, 0.1f, 0.18f };
            var distance = Mathf.Max(0.1f, Vector3.Dot(mid - Camera.transform.position, Camera.transform.forward));
            var viewHeight = Camera.orthographic ? Camera.orthographicSize * 2 : 2 * distance * Mathf.Tan(Camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            Vector4 View(Vector3 world, float radius)
            {
                var v = Camera.WorldToViewportPoint(world);
                var ry = radius / viewHeight;
                return new Vector4(v.x, v.y, ry / Camera.aspect, ry);
            }
            for (int k = 0; k < 6; k++) centers[k] = View(mid + delta * (offsets[k] * unit), sizes[k] * unit);
            composite.SetVectorArray("_Spot", centers);
            composite.SetFloatArray("_SpotGain", gains);
            composite.SetVector("_FaceCenter", View(mid + delta * new Vector3(0, -unit * 0.15f, 0), unit * 0.55f));
            var yaw = f.fillYaw * Mathf.Deg2Rad;
            composite.SetVector("_FillDir", new Vector4(Mathf.Sin(yaw), 0.35f, 0, 0));
            composite.SetFloat("_Brightness", f.brightness);
            composite.SetFloat("_Temperature", f.temperature);
            composite.SetFloat("_Fill", f.fill);
        }

        RenderTexture Occlusion(RenderTexture color, RenderTexture depth, float aspectRatio)
        {
            var s = State.shadow;
            if (composite == null) composite = stage.Own(new Material(Shader.Find("Hidden/YmiPhotoStudio/Composite")));
            var toLight = Camera.transform.InverseTransformDirection(LightDirection(State.lighting.key));
            composite.SetTexture("_Depth", depth);
            composite.SetFloat("_Aspect", aspectRatio);
            composite.SetFloat("_AO", s.ao);
            composite.SetFloat("_AORadius", s.aoRadius);
            composite.SetFloat("_Contact", s.contact);
            composite.SetVector("_LightDir", new Vector2(toLight.x, toLight.y).normalized);
            var mask = Mask(color.width, color.height, p => p.category != PartCategory.Face && p.category != PartCategory.Other && p.category != PartCategory.Eye && p.category != PartCategory.Lash && p.category != PartCategory.Brow &&
                (PartNames.Hair & PartNames.Bit(p.category)) == 0);
            composite.SetTexture("_Mask", mask);
            var next = Temp(color.width, color.height);
            Graphics.Blit(color, next, composite, 2);
            RenderTexture.ReleaseTemporary(mask);
            RenderTexture.ReleaseTemporary(color);
            return next;
        }
    }
}

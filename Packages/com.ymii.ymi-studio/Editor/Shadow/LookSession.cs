using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ymi.PhotoStudio
{
    public sealed partial class StudioSession
    {
        readonly List<List<Part>> parts = new List<List<Part>>();
        /// <summary>true の間は元のMaterialのまま描く(変更前との比較用)。</summary>
        public bool ShowOriginalLook;

        public IReadOnlyList<Part> Parts(int actor) => actor >= 0 && actor < parts.Count ? parts[actor] : new List<Part>();

        void ClearParts()
        {
            if (stage != null)
                foreach (var list in parts)
                    foreach (var p in list) if (p.clone != null) stage.Release(p.clone);
            parts.Clear();
        }

        void CollectParts()
        {
            ClearParts();
            foreach (var rig in Rigs)
            {
                var list = new List<Part>();
                foreach (var r in rig.Root.GetComponentsInChildren<Renderer>(true))
                {
                    if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
                    var path = PartNames.Path(r.transform, rig.Root.transform);
                    var materials = r.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        if (materials[i] == null) continue;
                        var auto = PartNames.Classify(r.name, materials[i].name);
                        list.Add(new Part
                        {
                            id = path + "#" + i, label = r.name + " / " + materials[i].name, renderer = r, slot = i,
                            original = materials[i], auto = auto, category = auto, casting = r.shadowCastingMode,
                        });
                    }
                }
                parts.Add(list);
            }
        }

        /// <summary>衣装の切り替えなどで差し替わったMaterialを、質感調整の「元」にする。</summary>
        void SyncOriginals(int actor)
        {
            if (actor >= parts.Count) return;
            foreach (var part in parts[actor])
            {
                if (part.renderer == null) continue;
                var materials = part.renderer.sharedMaterials;
                if (part.slot >= materials.Length || materials[part.slot] == null || materials[part.slot] == part.original || materials[part.slot] == part.clone) continue;
                part.original = materials[part.slot];
            }
        }

        static bool LilLike(Material m) => m.HasProperty("_ShadowReceive");

        /// <summary>撮影用の複製Materialへ変更を反映する。元のMaterialには一切書き込まない。</summary>
        void ApplyLooks()
        {
            var shadow = State.shadow;
            var face = State.face;
            for (int a = 0; a < parts.Count; a++)
            {
                var looks = State.actors[a].parts;
                foreach (var part in parts[a])
                {
                    var look = looks.FirstOrDefault(x => x.part == part.id);
                    part.category = look != null && look.category >= 0 ? (PartCategory)look.category : part.auto;
                }
                foreach (var group in parts[a].GroupBy(p => p.renderer))
                {
                    var materials = group.Key.sharedMaterials;
                    foreach (var part in group)
                    {
                        var look = looks.FirstOrDefault(x => x.part == part.id);
                        var inFace = (PartNames.FaceGroup & PartNames.Bit(part.category)) != 0;
                        var reduce = inFace ? face.shadowReduce : 0f;
                        var noReceive = shadow.avatarNoReceive;
                        var hideBangs = part.category == PartCategory.HairShadow && face.bangs > 0;
                        var needs = !ShowOriginalLook && ((look != null && (look.edits.Count > 0 || look.receive >= 0)) || reduce > 0 || noReceive || hideBangs);
                        if (!needs) { materials[part.slot] = part.original; continue; }

                        if (part.clone == null) part.clone = stage.Own(new Material(part.original));
                        var m = part.clone;
                        m.shader = part.original.shader;
                        m.CopyPropertiesFromMaterial(part.original);
                        if (look != null)
                        {
                            if (look.edits.Any(e => e.name.StartsWith("_Shadow")) && m.HasProperty("_UseShadow")) m.SetFloat("_UseShadow", 1);
                            foreach (var e in look.edits)
                            {
                                if (!m.HasProperty(e.name)) continue;
                                if (e.isColor) m.SetColor(e.name, e.color);
                                else m.SetFloat(e.name, e.value);
                            }
                        }
                        if (reduce > 0 && m.HasProperty("_ShadowStrength"))
                            m.SetFloat("_ShadowStrength", m.GetFloat("_ShadowStrength") * (1 - reduce));
                        if (hideBangs && m.HasProperty("_Color"))
                        {
                            var c = m.GetColor("_Color"); c.a *= 1 - face.bangs; m.SetColor("_Color", c);
                        }
                        var receive = noReceive ? 0 : look?.receive ?? -1;
                        if (receive >= 0 && LilLike(m))
                        {
                            if (receive == 1 && m.HasProperty("_UseShadow")) m.SetFloat("_UseShadow", 1);
                            foreach (var name in new[] { "_ShadowReceive", "_Shadow2ndReceive", "_Shadow3rdReceive" })
                                if (m.HasProperty(name)) m.SetFloat(name, receive);
                        }
                        materials[part.slot] = m;
                    }
                    group.Key.sharedMaterials = materials;
                }
            }
        }
    }
}

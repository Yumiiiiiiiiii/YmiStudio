using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ymi.PhotoStudio
{
    public enum PartCategory { Face, Brow, Lash, Eye, FrontHair, SideHair, BackHair, HairShadow, Ear, Body, Clothes, Accessory, Tail, Prop, Other }

    /// <summary>マテリアルスロット単位の「部位」。</summary>
    public sealed class Part
    {
        public string id;
        public string label;
        public Renderer renderer;
        public int slot;
        public Material original;
        public Material clone;
        public PartCategory auto;
        public PartCategory category;
        public ShadowCastingMode casting;
    }

    public static class PartNames
    {
        public static readonly string[] All =
            { "顔", "眉毛", "まつ毛", "瞳", "前髪", "横髪", "後ろ髪", "前髪の影メッシュ", "耳", "体(首・腕・手・脚を含む)", "衣装", "アクセサリー", "尻尾", "小物", "その他" };

        public static int Bit(PartCategory c) => 1 << (int)c;
        public static readonly int Hair = Bit(PartCategory.FrontHair) | Bit(PartCategory.SideHair) | Bit(PartCategory.BackHair);
        public static readonly int FaceGroup = Bit(PartCategory.Face) | Bit(PartCategory.Brow) | Bit(PartCategory.Lash) | Bit(PartCategory.Eye);

        public static PartCategory Classify(string renderer, string material)
        {
            var m = material.ToLowerInvariant();
            var r = renderer.ToLowerInvariant();
            var s = m + " " + r;
            bool Has(string text, params string[] keys) => keys.Any(text.Contains);
            if (Has(s, "hairshadow", "hair_shadow", "frontshadow")) return PartCategory.HairShadow;
            if (Has(m, "brow", "眉")) return PartCategory.Brow;
            if (Has(m, "lash", "まつ")) return PartCategory.Lash;
            if (Has(m, "eye", "pupil", "瞳")) return PartCategory.Eye;
            if ((m.EndsWith("_ex") || m.Contains("effect")) && !s.Contains("hair")) return PartCategory.Other;
            if (Has(m, "face", "顔")) return PartCategory.Face;
            if (Has(s, "tail", "尻尾") && !s.Contains("twintail")) return PartCategory.Tail;
            if (Has(s, "kemono", "cat_ear", "animalear", "耳")) return PartCategory.Ear;
            if (Has(s, "hair", "髪"))
            {
                if (Has(s, "front", "bang", "前")) return PartCategory.FrontHair;
                if (Has(s, "side", "横")) return PartCategory.SideHair;
                if (Has(s, "accessory", "ribbon")) return PartCategory.Accessory;
                return PartCategory.BackHair;
            }
            if (Has(m, "body", "skin", "肌")) return PartCategory.Body;
            if (Has(s, "access", "brooch", "glass", "ribbon", "horn", "wing", "ring", "pierc", "neck")) return PartCategory.Accessory;
            if (Has(s, "costume", "cloth", "outer", "inner", "under", "skirt", "top", "boots", "shoe", "leg", "arm", "hat", "beret", "sock", "stocking", "dress", "shirt"))
                return PartCategory.Clothes;
            if (Has(r, "face")) return PartCategory.Face;
            if (Has(r, "body")) return PartCategory.Body;
            return PartCategory.Other;
        }

        public static string Path(Transform t, Transform root)
        {
            var list = new List<string>();
            for (; t != null && t != root; t = t.parent)
            {
                var name = t.name;
                if (t.parent != null)
                {
                    int same = 0, index = 0;
                    foreach (Transform c in t.parent)
                        if (c.name == t.name) { if (c == t) index = same; same++; }
                    if (same > 1) name += "[" + index + "]";
                }
                list.Add(name);
            }
            list.Reverse();
            return string.Join("/", list);
        }
    }
}

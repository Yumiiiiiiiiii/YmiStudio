using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public class FilterDef { public string id, name; public Func<PostState> make; }

    public static class FilterLibrary
    {
        static FilterDef F(string id, string name, Action<PostState> set) => new FilterDef
        {
            id = id, name = name, make = () => { var p = new PostState { id = id }; set(p); return p; }
        };
        static Color C(float r, float g, float b) => new Color(r, g, b);

        public static readonly List<FilterDef> All = new List<FilterDef>
        {
            F("natural", "ナチュラル", p => { }),
            F("film", "フィルム風", p => { p.contrast = 0.96f; p.saturation = 0.88f; p.fade = 0.35f; p.grain = 0.3f; p.temperature = 0.1f; p.lift = C(0, 0.012f, 0.025f); p.vignette = 0.2f; }),
            F("cinematic", "シネマティック", p => { p.contrast = 1.1f; p.saturation = 0.92f; p.lift = C(-0.01f, 0.02f, 0.045f); p.gain = C(1.04f, 1.0f, 0.95f); p.vignette = 0.3f; p.bloom = 0.25f; }),
            F("pastel", "パステル", p => { p.contrast = 0.95f; p.saturation = 1.0f; p.fade = 0.16f; p.exposure = -0.03f; p.lift = C(0.03f, 0.02f, 0.045f); p.softness = 0.2f; p.vignette = 0; }),
            F("pale_pink", "淡いピンク", p => { p.contrast = 0.92f; p.tint = 0.22f; p.temperature = 0.06f; p.lift = C(0.05f, 0.01f, 0.03f); p.bloom = 0.3f; p.softness = 0.2f; p.vignette = 0; }),
            F("clear_blue", "青みの透明感", p => { p.temperature = -0.22f; p.exposure = -0.02f; p.contrast = 1.02f; p.saturation = 1.04f; p.lift = C(0, 0.015f, 0.04f); p.bloom = 0.3f; }),
            F("warm", "暖色", p => { p.temperature = 0.35f; p.saturation = 1.05f; p.lift = C(0.02f, 0.008f, 0); p.bloom = 0.2f; }),
            F("cool", "寒色", p => { p.temperature = -0.38f; p.saturation = 0.94f; p.contrast = 1.05f; }),
            F("mono", "モノクロ", p => { p.saturation = 0; p.contrast = 1.14f; p.vignette = 0.25f; p.grain = 0.15f; }),
            F("retro", "レトロ", p => { p.saturation = 0.78f; p.temperature = 0.28f; p.tint = -0.08f; p.fade = 0.6f; p.grain = 0.4f; p.vignette = 0.32f; p.chromatic = 0.3f; }),
            F("yume", "夢かわいい", p => { p.saturation = 1.08f; p.contrast = 0.96f; p.tint = 0.14f; p.lift = C(0.04f, 0.015f, 0.08f); p.bloom = 0.5f; p.bloomThreshold = 0.9f; p.softness = 0.35f; p.fade = 0.2f; }),
            F("night", "夜景", p => { p.contrast = 1.08f; p.saturation = 1.08f; p.temperature = -0.12f; p.lift = C(0, 0, 0.03f); p.bloom = 0.65f; p.bloomThreshold = 0.8f; p.vignette = 0.28f; }),
            F("punch", "高コントラスト", p => { p.contrast = 1.22f; p.saturation = 1.1f; p.sharpen = 0.3f; }),
            F("soft", "ふんわり", p => { p.softness = 0.4f; p.contrast = 0.97f; p.bloom = 0.3f; p.bloomThreshold = 0.92f; p.exposure = -0.08f; p.fade = 0.15f; p.sharpen = 0; }),
            F("anime", "アニメ調", p => { p.saturation = 1.15f; p.contrast = 1.06f; p.sharpen = 0.4f; p.bloom = 0.22f; p.vignette = 0; }),
        };

        public static FilterDef Get(string id) => All.FirstOrDefault(f => f.id == id) ?? All[0];
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public class LightingDef { public string id, name; public string[] tags; public Func<LightingState> make; }

    /// <summary>
    /// lilToonは追加ライトを最大値合成するため、FillとAmbientは環境光(SH)として扱い、
    /// Rim/Back/Topを追加ライトにする。明るさの調整はポスト側の露出が主。
    /// </summary>
    public static class LightingLibrary
    {
        static Color H(string s) => Builder.Hex(s);
        static LightState L(float yaw, float pitch, float intensity, float kelvin = 6500, bool shadow = false) => new LightState(yaw, pitch, intensity, kelvin, shadow);
        static LightState Off => LightState.Off();

        static LightingDef D(string id, string name, string tags, string ambient, LightState key, LightState fill, LightState rim, LightState back = null, LightState top = null) =>
            new LightingDef
            {
                id = id, name = name, tags = tags.Split(' '),
                make = () =>
                {
                    var state = JsonUtility.FromJson<LightingState>(JsonUtility.ToJson(new LightingState
                    {
                        id = id, ambient = H(ambient) * 0.84f, key = key, fill = fill, rim = rim, back = back ?? Off, top = top ?? Off
                    }));
                    state.key.intensity *= 0.82f;
                    return state;
                }
            };

        public static readonly List<LightingDef> All = new List<LightingDef>
        {
            D("natural", "自然光", "自然体 日常 清楚", "8f94a0", L(35, 40, 0.9f, 5800, true), L(-60, 10, 0.25f, 7000), L(150, 30, 0.35f)),
            D("soft_studio", "柔らかいスタジオ", "清楚 かわいい BOOTH 透明感", "a3a3a8", L(20, 28, 0.75f, 6200, true), L(-35, 10, 0.3f), L(155, 25, 0.3f)),
            D("three_point", "3点照明", "かっこいい BOOTH", "6c6e76", L(40, 35, 1.0f, 5800, true), L(-50, 5, 0.25f, 7000), L(140, 30, 0.8f, 8000)),
            D("high_key", "ハイキー", "清楚 透明感 商品", "c4c6cc", L(5, 30, 0.7f, 6500), L(-45, 0, 0.3f), L(160, 20, 0.3f), null, L(0, 80, 0.2f)),
            D("low_key", "ローキー", "ダーク かっこいい エモい", "1d1f27", L(65, 35, 1.0f, 5200, true), Off, L(-135, 25, 0.9f, 9000)),
            D("sunset", "夕焼け", "エモい 季節", "8c7478", L(70, 14, 1.05f, 3900, true), L(-60, 20, 0.2f, 9000), L(-140, 20, 0.8f, 2600)),
            D("morning", "朝日", "清楚 透明感 朝", "9a8f8c", L(-55, 22, 1.0f, 4300, true), L(50, 10, 0.3f, 7500), L(130, 25, 0.55f, 4000)),
            D("backlight", "逆光", "エモい 透明感 幻想的", "85808c", L(10, 25, 0.5f, 6000), L(-40, 5, 0.15f), L(165, 25, 1.2f, 4200), L(-160, 45, 0.9f, 4500)),
            D("moonlight", "月明かり", "夜 ダーク 幻想的", "4c5070", L(-40, 45, 0.65f, 8200, true), Off, L(140, 30, 0.9f).Tint(H("8fb4ff"))),
            D("night_city", "夜景", "夜 エモい", "3c3a58", L(30, 25, 0.65f, 5000, true), L(-55, 5, 0.3f).Tint(H("8fa0ff")), L(135, 20, 0.6f).Tint(H("ffd2a6")), L(-140, 25, 0.55f).Tint(H("a9dcff"))),
            D("neon", "ネオン", "サイバー かっこいい ダーク", "2a2045", L(15, 20, 0.45f, 8000), L(-60, 0, 0.35f).Tint(H("7a4dff")), L(120, 10, 1.3f).Tint(H("ff2fc0")), L(-120, 15, 1.3f).Tint(H("22d8ff"))),
            D("pink_blue", "ピンクと水色", "かわいい 夢 SNS", "8c86a8", L(10, 25, 0.55f, 6500, true), L(-70, 5, 0.3f).Tint(H("8fdcff")), L(115, 15, 0.9f).Tint(H("ff7fc0")), L(-115, 15, 0.9f).Tint(H("7fd4ff"))),
            D("fantasy", "幻想的", "幻想的 夢", "827e9e", L(-25, 40, 0.65f, 8000, true), L(60, 0, 0.2f).Tint(H("dcc4ff")), L(150, 30, 1.0f).Tint(H("7ff5e0")), L(-150, 30, 0.8f).Tint(H("b48cff"))),
            D("product", "商品撮影", "商品 BOOTH", "b0b0b2", L(25, 40, 0.75f, 6500, true), L(-45, 15, 0.35f), L(150, 30, 0.3f), null, L(0, 80, 0.2f)),
            D("anime", "アニメ調", "かわいい アニメ 元気", "b5b0bc", L(15, 20, 0.85f, 6500), L(-60, 0, 0.15f), L(140, 15, 0.7f)),
            D("cinematic", "映画風", "かっこいい エモい", "41505c", L(55, 25, 1.0f, 4200, true), L(-70, 5, 0.3f).Tint(H("4fa6b8")), L(-135, 25, 0.8f).Tint(H("6fc4d8"))),
            D("window", "窓から差し込む光", "日常 清楚 エモい 朝", "7e7a7c", L(75, 25, 1.05f, 4800, true), L(-30, 10, 0.2f), L(125, 30, 0.6f, 5200)),
            D("silhouette", "シルエット", "ダーク エモい", "07070a", L(180, 10, 0.2f, 6500), Off, L(160, 20, 1.0f, 3500), L(-160, 20, 1.0f, 3500)),
        };

        public static LightingDef Get(string id) => All.FirstOrDefault(l => l.id == id) ?? All[1];
    }
}

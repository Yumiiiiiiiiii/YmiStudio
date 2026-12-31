using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ymi.PhotoStudio
{
    /// <summary>Shadow / Shader タブ。</summary>
    public sealed partial class StudioWindow
    {
        bool compareLook;
        int partIndex, partScope;
        int ruleReceiver, ruleCaster = 4;

        void ShadowPanel(VisualElement p)
        {
            var s = State.shadow;
            var f = State.face;
            Controls.Toggle(p, "変更前を表示(比較)", compareLook, v => { compareLook = v; RequestRender(); }, "部位ごとの影と質感、除外ルール、顔ライト、AOを外して表示します(影の濃さや環境光は変わりません)。撮影結果には影響しません。");

            Controls.Header(p, "顔ライティング プリセット");
            var row = Controls.Row(p);
            row.style.flexWrap = Wrap.Wrap;
            for (int i = 0; i < FacePresets.Names.Length; i++)
            {
                var index = i;
                Controls.Button(row, FacePresets.Names[i], () => { Edit("face-preset", () => FacePresets.Apply(State, index)); RebuildDetail(); });
            }
            void Face(string label, float value, float min, float max, Action<float> set, string tip = null) =>
                Controls.Slider(p, label, min, max, value, 0, v => Edit("face-" + label, () => set(v)), tip);
            Face("顔の明るさ", f.brightness, -1, 1, v => State.face.brightness = v, "顔の範囲だけを合成で明るくします(実際のライトではありません)。");
            Face("目元の明るさ", f.eyes, -1, 1, v => State.face.eyes = v);
            Face("頬の明るさ", f.cheeks, -1, 1, v => State.face.cheeks = v);
            Face("鼻周辺", f.nose, -1, 1, v => State.face.nose = v);
            Face("顎下の影", f.chin, -1, 1, v => State.face.chin = v, "負の値で影を足します。");
            Face("肌の色温度", f.temperature, -1, 1, v => State.face.temperature = v);
            Face("顔の影を薄く", f.shadowReduce, 0, 1, v => State.face.shadowReduce = v);
            Face("前髪の影を軽減", f.bangs, 0, 1, v => State.face.bangs = v, "髪が顔へ落とす影を消し、影用メッシュがあれば薄くします。");
            Face("顔の補助光", f.fill, 0, 1, v => State.face.fill = v);
            Controls.Slider(p, "補助光の向き", -90, 90, f.fillYaw, -35, v => Edit("face-fillyaw", () => State.face.fillYaw = v), "カメラから見た左右。顔とカメラに追従します。");

            Controls.Header(p, "影の基本");
            Controls.Note(p, "有効/無効は「背景」タブの影、ライトごとの影は「照明」タブでも切り替えます。");
            void Shadow(string label, float value, float min, float max, float reset, Action<float> set, string tip = null) =>
                Controls.Slider(p, label, min, max, value, reset, v => Edit("shadow-" + label, () => set(v)), tip);
            Controls.Toggle(p, "柔らかい影(オフで硬い輪郭)", s.soft, v => Edit("shadow-soft", () => State.shadow.soft = v));
            Shadow("影の濃さ(倍率)", s.strength, 0, 2, 1, v => State.shadow.strength = v, "0で影なし。");
            Shadow("解像度", s.resolution, 256, 8192, 4096, v => State.shadow.resolution = Mathf.RoundToInt(v), "下げるとぼけた影になります。");
            Shadow("Shadow Bias", s.bias, 0, 0.2f, 0.01f, v => State.shadow.bias = v, "影の縞模様が出るときに上げます。");
            Shadow("Normal Bias", s.normalBias, 0, 2, 0.1f, v => State.shadow.normalBias = v);
            Shadow("Shadow Distance (0=自動)", s.distance, 0, 50, 0, v => State.shadow.distance = v);
            Controls.Dropdown(p, "Shadow Cascades", new[] { "0", "1", "2", "4" }, new[] { "プロジェクト設定", "なし", "2", "4" }, s.cascades.ToString(),
                v => Edit("shadow-cascades", () => State.shadow.cascades = int.Parse(v)));
            Shadow("環境光の強さ", s.ambient, 0, 2, 1, v => State.shadow.ambient = v);
            Shadow("間接光(フィル)の強さ", s.indirect, 0, 2, 1, v => State.shadow.indirect = v);
            Shadow("Ambient Occlusion", s.ao, 0, 1, 0, v => State.shadow.ao = v, "撮影専用の簡易処理。体と衣装にだけかかり、透過PNGでは無効です。");
            Shadow("AOの範囲", s.aoRadius, 0.005f, 0.05f, 0.015f, v => State.shadow.aoRadius = v);
            Shadow("Contact Shadow", s.contact, 0, 1, 0, v => State.shadow.contact = v, "画面内の深度から作る簡易的な接触影。透過PNGでは無効です。");
            Controls.Toggle(p, "アバターの影は床だけ(体に影を受けない)", s.avatarNoReceive, v => Edit("shadow-norecv", () => State.shadow.avatarNoReceive = v));
            Controls.Toggle(p, "背景の影をアバターに落とさない", s.backgroundNoCast, v => Edit("shadow-bg", () => State.shadow.backgroundNoCast = v));

            Controls.Header(p, "「この影だけ落とさない」ルール");
            Controls.Note(p, "受ける側の見えている範囲だけ、選んだ部位の影を消します。受け影があるマテリアル(Shaderタブで「受ける」)にだけ効きます。最大3件。");
            var groups = new (string name, int bits)[]
            {
                ("顔(眉・まつ毛・瞳)", PartNames.FaceGroup), ("体(首・腕・手・脚)", PartNames.Bit(PartCategory.Body)), ("衣装", PartNames.Bit(PartCategory.Clothes)),
                ("髪ぜんぶ", PartNames.Hair), ("前髪", PartNames.Bit(PartCategory.FrontHair)), ("瞳", PartNames.Bit(PartCategory.Eye)),
                ("アクセサリー", PartNames.Bit(PartCategory.Accessory)),
            };
            var names = groups.Select(g => g.name).ToArray();
            var ids = Enumerable.Range(0, groups.Length).Select(i => i.ToString()).ToArray();
            Controls.Dropdown(p, "受ける側", ids, names, ruleReceiver.ToString(), v => ruleReceiver = int.Parse(v));
            Controls.Dropdown(p, "落とす側", ids, names, ruleCaster.ToString(), v => ruleCaster = int.Parse(v));
            Controls.Button(p, "ルールを追加", () =>
            {
                if (State.shadow.rules.Count >= 3) { SetStatus("ルールは3件までです。"); return; }
                Edit("rule-add", () => State.shadow.rules.Add(new ShadowRule { receivers = groups[ruleReceiver].bits, casters = groups[ruleCaster].bits }));
                RebuildDetail();
            });
            string Name(int bits) => groups.Where(g => g.bits == bits).Select(g => g.name).FirstOrDefault() ?? "指定部位";
            foreach (var rule in s.rules.ToList())
            {
                var index = s.rules.IndexOf(rule);
                var line = Controls.Row(p);
                Controls.Toggle(line, $"{Name(rule.casters)} の影を {Name(rule.receivers)} に落とさない", rule.enabled, v => Edit("rule-on", () => State.shadow.rules[index].enabled = v)).AddToClassList("grow");
                Controls.Button(line, "削除", () => { Edit("rule-del", () => State.shadow.rules.RemoveAt(index)); RebuildDetail(); });
            }
            Controls.Note(p, "未対応: ライトを部位ごとに選ぶ機能、首・腕・手・脚を別々に扱うこと(体が1つのマテリアルのため)、手の影だけを顔から外すこと。");
        }

        static readonly (string prop, string label, float min, float max)[] LookFloats =
        {
            ("_ShadowStrength", "影の強度", 0, 1), ("_ShadowBorder", "1影の境界", 0, 1), ("_ShadowBlur", "1影のぼかし", 0, 1),
            ("_ShadowNormalStrength", "法線マップの影響", 0, 1), ("_Shadow2ndBorder", "2影の境界", 0, 1), ("_Shadow2ndBlur", "2影のぼかし", 0, 1),
            ("_Shadow3rdBorder", "3影の境界", 0, 1), ("_Shadow3rdBlur", "3影のぼかし", 0, 1), ("_ShadowEnvStrength", "影への環境光", 0, 1),
            ("_ShadowMainStrength", "影色にメイン色を混ぜる", 0, 1), ("_UseRim", "リムライト (0/1)", 0, 1), ("_RimBorder", "リムの境界", 0, 1),
            ("_RimBlur", "リムのぼかし", 0, 1), ("_UseBacklight", "逆光ライト (0/1)", 0, 1), ("_BacklightBorder", "逆光の境界", 0, 1),
            ("_BacklightBlur", "逆光のぼかし", 0, 1), ("_UseMatCap", "MatCap (0/1)", 0, 1), ("_MatCapBlend", "MatCapの強さ", 0, 1),
            ("_UseEmission", "Emission (0/1)", 0, 1), ("_EmissionBlend", "Emissionの強さ", 0, 1), ("_LightMinLimit", "明るさの下限", 0, 1),
            ("_LightMaxLimit", "明るさの上限", 0, 10), ("_MonochromeLighting", "ライト色を無彩色に", 0, 1), ("_AsUnlit", "Unlit化", 0, 1),
        };

        static readonly (string prop, string label)[] LookColors =
        {
            ("_ShadowColor", "1影の色"), ("_Shadow2ndColor", "2影の色(透明度=強さ)"), ("_Shadow3rdColor", "3影の色(透明度=強さ)"),
            ("_Color", "色味"), ("_RimColor", "リムの色"), ("_BacklightColor", "逆光の色"), ("_MatCapColor", "MatCapの色"), ("_EmissionColor", "Emissionの色"),
        };

        PartLook Look(string part)
        {
            var look = Actor.parts.FirstOrDefault(x => x.part == part);
            if (look == null) Actor.parts.Add(look = new PartLook { part = part });
            return look;
        }

        void ShaderPanel(VisualElement p)
        {
            EnsureRig();
            var parts = session.Parts(Mathf.Clamp(actorIndex, 0, session.Rigs.Count - 1));
            if (parts.Count == 0) { Controls.Note(p, "アバターを読み込んでください。"); return; }
            partIndex = Mathf.Clamp(partIndex, 0, parts.Count - 1);
            var part = parts[partIndex];
            Controls.Toggle(p, "変更前を表示(比較)", compareLook, v => { compareLook = v; RequestRender(); });
            var ids = Enumerable.Range(0, parts.Count).Select(i => i.ToString()).ToArray();
            var names = parts.Select((x, i) => $"{PartNames.All[(int)x.category]}: {x.label.Replace('/', '›')} ({i})").ToArray();
            Controls.Dropdown(p, "部位", ids, names, partIndex.ToString(), v => { partIndex = int.Parse(v); RebuildDetail(); });
            var categories = Enumerable.Range(0, PartNames.All.Length).Select(i => i.ToString()).ToArray();
            Controls.Dropdown(p, "分類(手動修正)", categories, PartNames.All, ((int)part.category).ToString(),
                v => { Edit("part-category", () => Look(part.id).category = int.Parse(v)); EnsureRig(); RebuildDetail(); });
            Controls.Dropdown(p, "変更の対象", new[] { "0", "1", "2" }, new[] { "この部位だけ", "同じ分類すべて", "アバター全体" }, partScope.ToString(), v => partScope = int.Parse(v));
            IEnumerable<Part> Targets() => partScope == 0 ? new[] { part } : parts.Where(x => partScope == 2 || x.category == part.category);
            void Each(string key, Action<PartLook> change) => Edit(key, () => { foreach (var t in Targets()) change(Look(t.id)); });

            var look = Actor.parts.FirstOrDefault(x => x.part == part.id);
            var m = part.original;
            var lil = m.HasProperty("_ShadowReceive");
            Controls.Toggle(p, "この部位の影を落とさない (Cast Shadows オフ)", look != null && look.castOff, v => Each("part-cast", l => l.castOff = v));
            if (lil)
            {
                var effective = look != null && look.receive >= 0 ? look.receive > 0 : m.GetFloat("_ShadowReceive") > 0;
                Controls.Dropdown(p, "影を受ける (現在: " + (effective ? "受ける" : "受けない") + ")", new[] { "-1", "0", "1" }, new[] { "元のまま", "受けない", "受ける" },
                    (look?.receive ?? -1).ToString(), v => { Each("part-receive", l => l.receive = int.Parse(v)); RebuildDetail(); });
            }
            else Controls.Note(p, "このShader (" + m.shader.name + ") は影の調整に対応していません。Poiyomiはこのプロジェクトに無いため未対応です。");
            Controls.Button(p, "この対象を元に戻す", () => { Edit("part-reset", () => { foreach (var t in Targets()) Actor.parts.RemoveAll(x => x.part == t.id); }); RebuildDetail(); });
            if (!lil) return;

            PropEdit Current(string prop) => look?.edits.FirstOrDefault(e => e.name == prop);
            void Set(string prop, float value, Color color, bool isColor) => Each("prop-" + prop, l =>
            {
                l.edits.RemoveAll(e => e.name == prop);
                l.edits.Add(new PropEdit { name = prop, value = value, color = color, isColor = isColor });
            });
            Controls.Header(p, "lilToon の影と質感(撮影用の複製にだけ適用)");
            foreach (var (prop, label) in LookColors)
            {
                if (!m.HasProperty(prop)) continue;
                var field = new ColorField(label) { value = Current(prop)?.color ?? m.GetColor(prop), showAlpha = true, hdr = prop == "_EmissionColor" };
                field.RegisterValueChangedCallback(e => Set(prop, 0, e.newValue, true));
                p.Add(field);
            }
            foreach (var (prop, label, min, max) in LookFloats)
            {
                if (!m.HasProperty(prop)) continue;
                var original = m.GetFloat(prop);
                Controls.Slider(p, label, min, max, Current(prop)?.value ?? original, original, v => Set(prop, v, default, false), prop + " (元の値 " + original.ToString("0.###") + ")");
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>MMDのモーフをアバターのBlendShapeへ対応づけて適用する。</summary>
    public static class MmdMorph
    {
        /// <summary>モーフ名 → ExpressionSlots の役割。</summary>
        static readonly Dictionary<string, string> Slots = new Dictionary<string, string>
        {
            { "あ", "mouthA" }, { "い", "mouthI" }, { "う", "mouthU" }, { "え", "mouthE" }, { "お", "mouthO" }, { "ん", "mouthN" },
            { "ワ", "mouthOpenSmile" }, { "▲", "mouthTri" }, { "∧", "mouthTri" }, { "ω", "mouthCat" }, { "にやり", "mouthGrin" },
            { "にっこり", "mouthSmile" }, { "口角上げ", "mouthSmile" }, { "口角下げ", "mouthFrown" }, { "口横広げ", "mouthWide" },
            { "ぺろっ", "tongue" }, { "てへぺろ", "tongue" },
            { "まばたき", "blink" }, { "笑い", "smileEye" }, { "ウィンク", "smileEyeL" }, { "ウィンク右", "smileEyeR" },
            { "ウィンク2", "blinkL" }, { "ウィンク2右", "blinkR" }, { "ウインク", "smileEyeL" }, { "ウインク右", "smileEyeR" },
            { "じと目", "jitoEye" }, { "びっくり", "surpriseEye" }, { "なごみ", "gentleEye" }, { "はぅ", "tightEye" },
            { "瞳小", "pupilSmall" }, { "瞳大", "pupilBig" }, { "はぁと", "heartEye" }, { "星目", "sparkle" },
            { "真面目", "browSerious" }, { "困る", "browTrouble" }, { "怒り", "browAngry" }, { "にこり", "browSmile" },
            { "上", "browUp" }, { "下", "browDown" },
            { "照れ", "blush" }, { "頬染め", "blush" }, { "赤面", "blush" }, { "涙", "tears" }, { "青ざめ", "dark" },
        };

        /// <summary>VRChatのViseme番号(sil PP FF TH DD kk CH SS nn RR aa E ih oh ou)。</summary>
        static readonly Dictionary<string, int> Visemes = new Dictionary<string, int> { { "あ", 10 }, { "え", 11 }, { "い", 12 }, { "お", 13 }, { "う", 14 }, { "ん", 8 } };

        static string[] ReadVisemes(GameObject source)
        {
            if (source == null) return null;
            var descriptor = source.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == "VRCAvatarDescriptor");
            if (descriptor == null) return null;
            var property = new SerializedObject(descriptor).FindProperty("VisemeBlendShapes");
            if (property == null || !property.isArray || property.arraySize < 15) return null;
            return Enumerable.Range(0, property.arraySize).Select(i => property.GetArrayElementAtIndex(i).stringValue).ToArray();
        }

        /// <summary>自動の対応。見つからないモーフは空のリスト。</summary>
        public static List<MorphTarget> Auto(string morph, ICollection<string> shapes, IDictionary<string, string> normalized, string[] visemes)
        {
            MorphTarget T(string shape) => new MorphTarget { shape = shape };
            if (shapes.Contains(morph)) return new List<MorphTarget> { T(morph) };
            if (normalized.TryGetValue(Key(morph), out var same)) return new List<MorphTarget> { T(same) };
            if (Slots.TryGetValue(morph, out var slot))
            {
                var name = ExpressionSlots.Resolve(slot, shapes);
                if (name != null) return new List<MorphTarget> { T(name) };
                // 片目の指定がないアバターは、両目の笑顔ではなく何もしない(意図しない目閉じを避ける)
            }
            if (visemes != null && Visemes.TryGetValue(morph, out var i) && shapes.Contains(visemes[i])) return new List<MorphTarget> { T(visemes[i]) };
            return new List<MorphTarget>();
        }

        static string Key(string name) => MmdText.Normalize(name).ToLowerInvariant().Replace(" ", "").Replace("_", "");

        public static HashSet<string> AllShapes(AvatarRig rig)
        {
            var set = new HashSet<string>();
            foreach (var r in rig.Renderers)
                for (int i = 0; i < r.sharedMesh.blendShapeCount; i++) set.Add(r.sharedMesh.GetBlendShapeName(i));
            return set;
        }

        /// <summary>モーション内の各モーフの対応先。手動の指定があれば優先する。</summary>
        public static List<MorphEntry> Resolve(AvatarRig rig, IEnumerable<string> morphs, MmdMapping map)
        {
            // 顔のメッシュにある名前を優先し、衣装側だけの名前も拾う
            var face = FaceController.ShapeNames(rig);
            var all = AllShapes(rig);
            var normalized = new Dictionary<string, string>();
            foreach (var s in face.Concat(all)) if (!normalized.ContainsKey(Key(s))) normalized[Key(s)] = s;
            var visemes = ReadVisemes(rig.Source);
            var manual = map?.morphs.GroupBy(e => MmdText.Normalize(e.morph)).ToDictionary(g => g.Key, g => g.Last());
            return morphs.Select(name =>
            {
                if (manual != null && manual.TryGetValue(name, out var e)) return e;
                return new MorphEntry { morph = name, targets = Auto(name, all, normalized, visemes) };
            }).OrderBy(e => e.priority).ToList();
        }

        /// <summary>seconds 秒のモーフを適用する。モーフが無いモーションは何もしない。</summary>
        public static void Apply(AvatarRig rig, IReadOnlyList<VmdMotion> motions, double seconds, float strength, bool mirror, MmdMapping map)
        {
            var weights = new Dictionary<string, float>();
            foreach (var motion in motions)
                if (motion != null)
                    foreach (var kv in motion.morphs)
                        weights[mirror ? MirrorName(kv.Key) : kv.Key] = MmdCurve.Morph(kv.Value, (float)(seconds * VmdMotion.Fps));
            if (weights.Count == 0) return;

            var values = new Dictionary<string, float>();
            foreach (var entry in Resolve(rig, weights.Keys, map))
            {
                if (!weights.TryGetValue(MmdText.Normalize(entry.morph), out var w)) continue;
                foreach (var target in entry.targets)
                {
                    var v = Mathf.Clamp01(w) * target.weight * strength * 100;
                    values.TryGetValue(target.shape, out var old);
                    // add=false は優先順位の高い指定で置き換える。0のときは上書きしない
                    values[target.shape] = entry.add ? old + v : v > 0.01f ? v : old;
                }
            }

            // まぶたを閉じる形の合計が100%を超えると破綻するので按分する
            var lids = new HashSet<string>(ExpressionSlots.LidClosing.Concat(new[] { "blinkL", "blinkR", "smileEyeL", "smileEyeR" })
                .Select(s => ExpressionSlots.Resolve(s, values.Keys)).Where(n => n != null));
            var total = lids.Sum(n => values[n]);
            if (total > 100)
                foreach (var n in lids) values[n] *= 100 / total;

            foreach (var r in rig.Renderers)
                foreach (var kv in values)
                {
                    var i = r.sharedMesh.GetBlendShapeIndex(kv.Key);
                    if (i >= 0) r.SetBlendShapeWeight(i, Mathf.Clamp(Mathf.Max(r.GetBlendShapeWeight(i), kv.Value), 0, 100));
                }
        }

        static string MirrorName(string name) =>
            name.EndsWith("右") ? name.Substring(0, name.Length - 1)
            : name == "ウィンク" || name == "ウィンク2" || name == "ウインク" ? name + "右" : name;
    }
}

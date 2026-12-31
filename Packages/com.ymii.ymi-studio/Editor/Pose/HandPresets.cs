using System.Linq;

namespace Ymi.PhotoStudio
{
    public class HandPreset
    {
        public string id, name;
        public float[] curl;      // 親指, 人差し指, 中指, 薬指, 小指 (0..1)
        public float spread;
        public HandPreset(string id, string name, float spread, float t, float i, float m, float r, float l)
        { this.id = id; this.name = name; this.spread = spread; curl = new[] { t, i, m, r, l }; }
    }

    public static class HandPresets
    {
        public static readonly HandPreset[] All =
        {
            new HandPreset("relaxed", "自然な脱力", 0.1f, 0.15f, 0.18f, 0.28f, 0.36f, 0.42f),
            new HandPreset("fist", "グー", 0f, 0.7f, 1f, 1f, 1f, 1f),
            new HandPreset("open", "パー", 0.9f, -0.1f, 0f, 0f, 0f, 0f),
            new HandPreset("flat", "そろえた手", 0f, 0.1f, 0.03f, 0.04f, 0.06f, 0.08f),
            new HandPreset("peace", "ピース", 0.8f, 0.85f, 0f, 0f, 0.95f, 1f),
            new HandPreset("point", "指差し", 0.1f, 0.6f, 0f, 0.95f, 1f, 1f),
            new HandPreset("finger_heart", "指ハート", 0f, 0.35f, 0.5f, 0.9f, 0.95f, 1f),
            new HandPreset("ok", "OKサイン", 0.5f, 0.55f, 0.6f, 0.12f, 0.15f, 0.2f),
            new HandPreset("thumbs_up", "サムズアップ", 0f, -0.2f, 1f, 1f, 1f, 1f),
            new HandPreset("paw", "猫の手", 0.15f, 0.5f, 0.6f, 0.62f, 0.64f, 0.66f),
            new HandPreset("hold", "物を持つ手", 0.05f, 0.35f, 0.5f, 0.58f, 0.64f, 0.68f),
            new HandPreset("cheek", "頬に添える手", 0.1f, 0.05f, 0.12f, 0.2f, 0.3f, 0.36f),
            new HandPreset("pray", "祈る手", 0f, 0.05f, 0.04f, 0.04f, 0.05f, 0.06f),
            new HandPreset("phone", "スマホを持つ手", 0.05f, 0.2f, 0.32f, 0.48f, 0.55f, 0.6f),
            new HandPreset("heart_half", "ハート(片手)", 0f, 0.1f, 0.45f, 0.5f, 0.55f, 0.6f),
        };

        public static HandPreset Get(string id) => All.FirstOrDefault(p => p.id == id) ?? All[0];
    }
}

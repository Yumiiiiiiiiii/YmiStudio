using UnityEngine;

namespace Ymi.PhotoStudio
{
    public static class Wind
    {
        public static readonly string[] Types = { "方向風", "放射状", "点", "渦" };

        static float Noise(int seed, float x, float y) => Mathf.PerlinNoise(seed * 0.137f + x, seed * 0.071f + y) * 2 - 1;

        public static Vector3 Acceleration(WindState w, Vector3 at, float time, int category, Quaternion facing)
        {
            if (w == null || w.sources.Count == 0) return Vector3.zero;
            var sum = Vector3.zero;
            var period = Mathf.Max(0.1f, w.period);
            foreach (var s in w.sources)
            {
                if (!s.enabled || s.strength == 0) continue;
                Vector3 direction;
                var falloff = 1f;
                var offset = at - s.position;
                switch (s.type)
                {
                    case 0:
                        direction = facing * (Quaternion.Euler(-s.pitch, s.yaw, 0) * Vector3.forward);
                        break;
                    case 3:
                        direction = Vector3.Cross(Vector3.up, offset).normalized;
                        falloff = Mathf.Clamp01(1 - offset.magnitude / Mathf.Max(0.1f, s.radius));
                        break;
                    default:
                        direction = offset.normalized;
                        if (s.type == 1) direction = new Vector3(direction.x, 0, direction.z).normalized;
                        falloff = Mathf.Clamp01(1 - offset.magnitude / Mathf.Max(0.1f, s.radius));
                        break;
                }
                var gust = 1 + w.gust * Mathf.Sin(time / period * Mathf.PI * 2 + w.seed);
                sum += direction * (s.strength * falloff * gust);
            }
            if (w.turbulence > 0)
            {
                var q = at * 3;
                var t = time / period;
                sum += new Vector3(Noise(w.seed, q.y + t, q.z), Noise(w.seed + 1, q.x + t, q.z), Noise(w.seed + 2, q.x, q.y + t))
                       * (w.turbulence * sum.magnitude);
            }
            return sum;
        }

        public static readonly string[] PresetNames =
        { "無風", "そよ風", "春風", "海風", "横風", "向かい風", "追い風", "強風", "突風", "ゆっくりした揺れ", "重力の弱い空間", "水中", "浮遊感", "振り返った瞬間", "ジャンプした瞬間" };

        /// <summary>向きはアバターの正面(+Z)基準。重力と減衰も合わせて返す。</summary>
        public static void Preset(int index, WindState w, out float gravity, out float damping)
        {
            gravity = 1; damping = 1;
            w.sources.Clear();
            w.gust = 0.25f; w.turbulence = 0.2f; w.period = 2f;
            void Add(float yaw, float pitch, float strength, int type = 0)
                => w.sources.Add(new WindSource { yaw = yaw, pitch = pitch, strength = strength, type = type, position = new Vector3(0, 0.8f, 0), radius = 2 });
            switch (index)
            {
                case 1: Add(70, 0, 0.18f); break;
                case 2: Add(110, 8, 0.3f); w.turbulence = 0.4f; break;
                case 3: Add(140, 4, 0.45f); w.gust = 0.45f; break;
                case 4: Add(90, 0, 0.55f); break;
                case 5: Add(180, 0, 0.55f); break;
                case 6: Add(0, 0, 0.5f); break;
                case 7: Add(100, 0, 1.1f); w.turbulence = 0.35f; break;
                case 8: Add(100, 10, 0.8f); w.gust = 1f; w.period = 1f; break;
                case 9: Add(60, 0, 0.15f); w.period = 5f; w.gust = 0.8f; break;
                case 10: gravity = -0.1f; damping = 1.2f; Add(30, 30, 0.08f); break;
                case 11: gravity = 0.15f; damping = 1.6f; Add(45, 20, 0.25f); w.period = 6f; w.turbulence = 0.5f; break;
                case 12: gravity = -0.12f; Add(0, 85, 0.2f); break;
                case 13: Add(0, 0, 0.7f, 3); w.gust = 0; w.turbulence = 0; break;
                case 14: gravity = -0.05f; Add(0, 90, 0.18f); w.gust = 0; break;
            }
        }
    }
}

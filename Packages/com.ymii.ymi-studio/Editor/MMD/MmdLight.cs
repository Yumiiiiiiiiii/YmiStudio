using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>VMDのライトとセルフ影のキーを、撮影のキーライトへ移す。</summary>
    public static class MmdLight
    {
        public static void Apply(VmdMotion motion, float frame, LightState light)
        {
            if (motion == null || light == null) return;
            if (motion.shadows.Count > 0)
                // 影の有無は切り替えなので補間しない
                light.shadows = motion.shadows[MmdCurve.Index(motion.shadows, frame, k => k.frame)].mode != 0;
            if (motion.lights.Count == 0) return;
            var at = MmdCurve.Index(motion.lights, frame, k => k.frame);
            var a = motion.lights[at];
            var b = motion.lights[Mathf.Min(at + 1, motion.lights.Count - 1)];
            var t = b.frame > a.frame ? Mathf.Clamp01((frame - a.frame) / (b.frame - a.frame)) : 0;
            var color = Color.Lerp(a.color, b.color, t);
            var toLight = -MmdRetarget.Convert(Vector3.Lerp(a.direction, b.direction, t));
            if (toLight.sqrMagnitude < 1e-6f) return;
            toLight.Normalize();
            light.enabled = true;
            // MMDの標準の色(154/255)を強さ1として扱う
            var max = Mathf.Max(color.r, color.g, color.b, 1e-3f);
            light.color = new Color(color.r / max, color.g / max, color.b / max);
            light.intensity = Mathf.Clamp(max / 0.6f, 0, 2);
            light.temperature = 6500;
            light.world = true;
            light.yaw = Mathf.Atan2(toLight.x, toLight.z) * Mathf.Rad2Deg;
            light.pitch = Mathf.Asin(Mathf.Clamp(toLight.y, -1, 1)) * Mathf.Rad2Deg;
        }
    }
}

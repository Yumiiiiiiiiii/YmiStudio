using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>立ち姿から始まり立ち姿で終わるしぐさ。続けて並べても継ぎ目ができない。</summary>
    public static partial class MotionLibrary
    {
        /// <summary>首をかしげてほほえむ。目が先に動き、頭、胸、腰の順についてくる。</summary>
        static Func<float, float, PerformanceFrame> Tilting()
        {
            var roll = C(0.35f, 0, 0.55f, -1.2f, 1.05f, 13, 1.35f, 11.5f, 2.3f, 12, 2.95f, 0);
            var yaw = C(0.25f, 0, 0.8f, 5, 2.3f, 4, 2.9f, 0);
            var pitch = C(0.35f, 0, 0.6f, 3, 1.1f, 1, 2.3f, 1.5f, 2.95f, 0);
            var shift = C(0.3f, 0, 1.1f, 0.022f, 1.9f, 0.022f, 2.55f, 0);
            var eyes = C(0.1f, 0, 0.25f, 6, 0.9f, 0, 3, 0);
            var smile = C(0, 0.4f, 0.4f, 0.4f, 1.0f, 1, 2.4f, 1, 3, 0.7f);
            return (t, raw) =>
            {
                var x = shift.At(t);
                var b = Breathing(raw / 4);
                return new PerformanceFrame
                {
                    hipsOffset = new Vector3(x, -0.008f * shift.At(t) / 0.022f, 0),
                    hips = new Vector3(0, 0, 100 * x),
                    spine = new Vector3(0, 0, -60 * shift.At(t - 0.1f)),
                    chest = new Vector3(-b, yaw.At(t - 0.16f) * 0.4f, 0.22f * roll.At(t - 0.14f)),
                    neck = new Vector3(0, 0.35f * yaw.At(t - 0.04f), 0.4f * roll.At(t - 0.04f)),
                    head = new Vector3(pitch.At(t), 0.65f * yaw.At(t), 0.6f * roll.At(t)),
                    eyeYaw = eyes.At(t),
                    expression = smile.At(t),
                    left = new ArmFrame { elbowAdd = 3 + 6 * shift.At(t - 0.3f) / 0.022f },
                    right = new ArmFrame { elbowAdd = 6 - 2 * shift.At(t - 0.42f) / 0.022f },
                };
            };
        }

        /// <summary>髪に手をやり、なでおろして下ろす。頭が手のほうへ先に傾く。</summary>
        static Func<float, float, PerformanceFrame> HairTouch()
        {
            var target = ArmTarget.Pose("hair_ear");
            var upper = C(0.3f, 0, 0.62f, 0.4f, 1.05f, 1.03f, 1.2f, 1, 2.75f, 1, 3.2f, 0.42f, 3.65f, -0.015f, 3.85f, 0);
            var elbow = C(0.28f, 0, 0.6f, 0.62f, 0.98f, 1.02f, 1.15f, 1, 2.82f, 1, 3.2f, 0.4f, 3.68f, 0);
            var palm = C(0.35f, 0, 0.75f, 0.5f, 1.12f, 1, 2.9f, 1, 3.4f, 0.3f, 3.75f, 0);
            var open = C(0.4f, 0, 0.95f, 1, 2.9f, 1, 3.6f, 0);
            var stroke = C(1.25f, 0, 1.75f, 1, 2.05f, 0.85f, 2.55f, 1.1f, 2.9f, 0.4f, 3.3f, 0);
            var roll = C(0.15f, 0, 0.95f, 8, 1.8f, 9.5f, 2.8f, 8, 3.8f, 0);
            var yaw = C(0.2f, 0, 1.0f, -5, 1.6f, -4, 2.3f, 3, 3.0f, 2, 3.9f, 0);
            var shift = C(0.25f, 0, 1.1f, -0.018f, 2.8f, -0.018f, 3.9f, 0);
            var eyes = C(0.1f, 0, 0.3f, -6, 1.2f, -2, 2.0f, 2, 2.4f, 0);
            float[] soft = { 0.12f, 0.06f, 0.12f, 0.2f, 0.28f };
            return (t, raw) =>
            {
                var x = shift.At(t);
                var s = stroke.At(t);
                return new PerformanceFrame
                {
                    hipsOffset = new Vector3(x, -0.006f * x / -0.018f, 0),
                    hips = new Vector3(0, 0, 100 * x),
                    spine = new Vector3(0, 0, -60 * shift.At(t - 0.1f)),
                    chest = new Vector3(-Breathing(raw / 4), 0.4f * yaw.At(t - 0.15f), 0.2f * roll.At(t - 0.15f)),
                    neck = new Vector3(0, 0.35f * yaw.At(t), 0.4f * roll.At(t)),
                    head = new Vector3(2 * upper.At(t - 0.1f), 0.65f * yaw.At(t), 0.6f * roll.At(t)),
                    eyeYaw = eyes.At(t),
                    left = new ArmFrame { elbowAdd = 2 + 5 * upper.At(t - 0.35f) },
                    right = new ArmFrame
                    {
                        target = target, upper = upper.At(t), elbow = elbow.At(t), palm = palm.At(t),
                        elbowAdd = 12 * upper.At(t) - 8 * s, upperSwing = -18 * upper.At(t) - 3 * s, clavicleUp = 3 * upper.At(t),
                        wristFlex = -8 * upper.At(t - 0.08f) + 14 * stroke.At(t - 0.1f),
                        curl = Fingers(open, t, soft, 0.07f * stroke.At(t - 0.12f)),
                        spread = 0.25f,
                    },
                };
            };
        }

        /// <summary>顔の横でピースをして、少し遅れてウインクする。</summary>
        static Func<float, float, PerformanceFrame> PeaceWink()
        {
            var target = ArmTarget.Pose("face_peace");
            var upper = C(0.12f, 0, 0.4f, 0.5f, 0.78f, 1.05f, 0.95f, 1, 1.95f, 1, 2.4f, 0.45f, 2.85f, -0.015f, 2.98f, 0);
            var elbow = C(0.1f, 0, 0.36f, 0.62f, 0.72f, 1.04f, 0.92f, 1, 2.0f, 1, 2.45f, 0.4f, 2.92f, 0);
            var palm = C(0.15f, 0, 0.55f, 0.5f, 0.9f, 1, 2.0f, 1, 2.55f, 0.35f, 2.96f, 0);
            var open = C(0.3f, 0, 0.75f, 1.06f, 0.92f, 1, 2.1f, 1, 2.7f, 0);
            var roll = C(0.18f, 0, 0.6f, -1, 0.95f, 10, 1.2f, 8.5f, 2.2f, 9, 2.95f, 0);
            var shift = C(0.15f, 0, 0.75f, 0.024f, 0.95f, 0.02f, 2.25f, 0.02f, 2.95f, 0);
            var bounce = C(0.15f, 0, 0.35f, -0.01f, 0.7f, 0.006f, 0.95f, -0.002f, 1.2f, 0, 3, 0);
            var pop = C(0.85f, 0, 1.05f, 1, 1.32f, -0.35f, 1.57f, 0.15f, 1.85f, 0, 3, 0);
            var smile = C(0, 0.4f, 0.3f, 0.4f, 0.7f, 1, 2.4f, 1, 3, 0.7f);
            var shape = HandPresets.Get("peace").curl;
            var spread = HandPresets.Get("peace").spread;
            return (t, raw) =>
            {
                var x = shift.At(t);
                // ウインクは手が着いた直後に閉じ、少し保ってから開く
                var wink = t >= 1.0f && t < 1.65f;
                return new PerformanceFrame
                {
                    hipsOffset = new Vector3(-x, -0.004f + bounce.At(t), 0),
                    hips = new Vector3(0, 0, -100 * x),
                    spine = new Vector3(0, 0, 60 * shift.At(t - 0.08f)),
                    chest = new Vector3(-Breathing(raw / 4), 3 * upper.At(t - 0.05f), -0.2f * roll.At(t - 0.12f)),
                    neck = new Vector3(0, 0, -0.4f * roll.At(t - 0.03f)),
                    head = new Vector3(-2 * upper.At(t - 0.1f), 3 * upper.At(t - 0.06f), -0.6f * roll.At(t)),
                    expression = wink ? 1 : smile.At(t),
                    face = wink ? "wink_r" : null,
                    left = new ArmFrame { elbowAdd = 2 + 7 * upper.At(t - 0.25f) },
                    right = new ArmFrame
                    {
                        target = target, upper = upper.At(t), elbow = elbow.At(t), palm = palm.At(t),
                        clavicleUp = 4 * upper.At(t),
                        wristDeviation = 6 * pop.At(t - 0.05f), swing = 8 * upper.At(t) + 3 * pop.At(t), upperSwing = 5 * upper.At(t),
                        curl = Fingers(open, t, shape), spread = Mathf.LerpUnclamped(0.1f, spread, open.At(t - 0.04f)),
                    },
                };
            };
        }

        static IEnumerable<MotionDef> Gestures() => new[]
        {
            Performed("日常", "tilt", "首をかしげる", 3, "gentle", Tilting()),
            Performed("日常", "hair_touch", "髪を触る", 4, "gentle", HairTouch()),
            Performed("かわいい", "peace", "ピース", 3, "big_smile", PeaceWink()),
        };
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>
    /// 演技として作り込んだモーション。腕は解剖学的な角度で指定し、胴体・肩・肘・手首・指の動き出しと
    /// 停止をずらしている。すべて時刻だけで決まる。
    /// </summary>
    public static partial class MotionLibrary
    {
        static readonly float[] Relaxed = { 0.15f, 0.18f, 0.28f, 0.36f, 0.42f };
        static readonly float[] OpenHand = { 0.05f, 0.04f, 0.08f, 0.13f, 0.18f };

        static Curve1 C(params float[] pairs) => new Curve1(pairs);

        /// <summary>指ごとに少しずつ遅らせて、脱力した手から目標の形へ。人差し指が先に動く。</summary>
        static float[] Fingers(Curve1 open, float t, float[] target, float ripple = 0)
        {
            var result = new float[5];
            float[] lag = { 0.015f, 0f, 0.012f, 0.025f, 0.037f };
            for (int i = 0; i < 5; i++) result[i] = Mathf.LerpUnclamped(Relaxed[i], target[i], open.At(t - lag[i])) + (i > 0 ? ripple : 0);
            return result;
        }

        static MotionDef Performed(string category, string id, string name, float length, string expression, Func<float, float, PerformanceFrame> f) =>
            new MotionDef { id = id, name = name, category = category, length = length, expression = expression, perform = f };

        // ---- 手を振る ----

        sealed class WaveStyle
        {
            public ArmTarget raised = ArmTarget.Angles(40, 34, new Vector3(0.15f, 0.93f, 0.3f), new Vector3(-0.1f, 0, 1));
            public float[] swing = { 0.86f, 0, 0.98f, -3, 1.17f, 14, 1.40f, -12, 1.64f, 17, 1.89f, -12, 2.15f, 11, 2.42f, -6, 2.68f, 0 };
            public float clavicle = 6, chestRoll = -3.5f, hips = 0.025f, headRoll = 8, headPitch = -2, headYaw = 5, wrist = 1;
            public float end = 2.7f;       // 下ろし始める時刻
            public float lower = 1;        // 下ろす時間の倍率
            public float delay;            // 上げ始めを遅らせる秒数
            public float turn;             // 最初に体を背けている角度
            public bool both, lookAway;
            public float Length => end + 1.3f * lower;
        }

        /// <summary>往復の振幅を順に指定して、振りの曲線を作る。</summary>
        static float[] Swing(float start, float hz, float pause, params float[] amplitudes)
        {
            var keys = new List<float> { start - 0.14f, 0 };
            var half = 0.5f / hz;
            var t = start;
            for (int i = 0; i < amplitudes.Length; i++)
            {
                if (pause > 0 && i == amplitudes.Length / 2) { keys.Add(t - half * 0.4f); keys.Add(0); t += pause; keys.Add(t - half * 0.6f); keys.Add(0); }
                keys.Add(t); keys.Add((i % 2 == 0 ? -1 : 1) * amplitudes[i]);
                t += half;
            }
            keys.Add(t); keys.Add(0);
            return keys.ToArray();
        }

        /// <summary>気づく → 準備 → 腕を上げる → 振る → 収束 → 下ろす → 余韻。</summary>
        static Func<float, float, PerformanceFrame> Waving(WaveStyle w)
        {
            var e = w.end; var k = w.lower;
            float E(float after) => e + after * k;
            var upper = C(0.41f, 0, 0.62f, 0.44f, 0.97f, 1.06f, 1.14f, 1, E(0), 1, E(0.58f), 0.45f, E(1.06f), -0.02f, E(1.26f), 0);
            var elbow = C(0.38f, 0, 0.62f, 0.66f, 0.9f, 1.04f, 1.06f, 1, E(0.08f), 1, E(0.62f), 0.42f, E(1.08f), 0);
            var palm = C(0.4f, 0, 0.6f, 0.4f, 0.82f, 0.88f, 1.06f, 1, E(0.22f), 1, E(0.78f), 0.3f, E(1.16f), 0);
            var clavicle = C(0.39f, 0, 0.66f, w.clavicle * 0.33f, 1.02f, w.clavicle, E(0.16f), w.clavicle, E(0.7f), w.clavicle * 0.23f, E(1.1f), 0);
            var swing = new Curve1(w.swing);
            var extension = C(0.55f, 0, 0.95f, -16, E(0.05f), -16, E(0.4f), -6, E(0.75f), 6, E(1.0f), 3, E(1.22f), 0);
            var open = C(0.46f, 0, 0.76f, 1, E(0.38f), 1, E(0.72f), 0.3f, E(1.1f), 0);
            var shift = C(0.18f, 0, 0.5f, 1, E(0.2f), 1, E(1.22f), 0);
            var chestRoll = C(0.2f, 0, 0.46f, 1.5f, 1.08f, w.chestRoll, E(0.15f), w.chestRoll, E(1.1f), 0);
            var chestYaw = C(0.3f, 0, 1.0f, 3.5f, E(0.25f), 3.2f, E(1.16f), 0);
            var headYaw = C(0.07f, 0, 0.4f, w.headYaw, E(-0.4f), w.headYaw * 0.8f, E(0.6f), w.headYaw * 0.64f, E(1.25f), 0);
            var headPitch = C(0.07f, 0, 0.36f, w.headPitch, E(-0.1f), w.headPitch, E(0.08f), w.headPitch + 3.2f, E(0.3f), w.headPitch + 1, E(1.25f), 0);
            var headRoll = C(0.25f, 0, 1.12f, w.headRoll, 1.9f, w.headRoll * 0.8f, E(0.2f), w.headRoll, E(1.26f), 0);
            var smile = C(0, 0.3f, 0.12f, 0.3f, 0.48f, 1, E(0.9f), 1, E(1.3f), 0.85f);
            var eyes = w.lookAway ? C(0, 0, 0.2f, -7, 1.3f, -7, 1.55f, 0) : C(0, 0, 0.12f, 4, 0.5f, 0.5f, E(0.9f), 0);
            var other = C(0.52f, 0, 1.16f, 3.4f, E(0.2f), 3, E(1.05f), 0);
            var turned = C(0.1f, 0, 0.9f, 1);

            ArmFrame Waver(float t, float scale)
            {
                var s = swing.At(t) * scale;
                return new ArmFrame
                {
                    target = w.raised,
                    upper = upper.At(t), elbow = elbow.At(t), palm = palm.At(t),
                    swing = s,
                    upperSwing = 0.08f * swing.At(t - 0.02f) * scale,
                    clavicleUp = clavicle.At(t), clavicleForward = clavicle.At(t - 0.02f) * 0.5f,
                    wristDeviation = Mathf.Clamp(0.7f * w.wrist * swing.At(t - 0.1f) * scale, -20, 20),
                    wristFlex = extension.At(t) + 0.16f * w.wrist * swing.At(t - 0.08f) * scale,
                    curl = Fingers(open, t, OpenHand, 0.0018f * swing.At(t - 0.1f) * scale),
                    spread = Mathf.Lerp(0.1f, 0.45f, open.At(t - 0.03f)),
                };
            }

            return (time, raw) =>
            {
                var t = time - w.delay;
                var breath = Mathf.Sin(raw * Mathf.PI * 2 / 4.1f);
                var side = w.both ? 0 : 1;
                float Away(float lag, float degrees) => -degrees * (w.turn > 0 ? 1 - turned.At(time - lag) : 0) * w.turn;
                var f = new PerformanceFrame
                {
                    hipsOffset = new Vector3(-w.hips * side, -0.006f, 0) * shift.At(t),
                    hips = new Vector3(0, Away(0.28f, 35), -100 * w.hips * side * shift.At(t - 0.03f)),
                    spine = new Vector3(0, chestYaw.At(t) * 0.35f * side, chestRoll.At(t) * 0.4f * side),
                    chest = new Vector3(-0.6f * breath, chestYaw.At(t - 0.02f) * 0.65f * side + Away(0.18f, 20),
                                        (chestRoll.At(t) * 0.6f + 0.05f * swing.At(t)) * side),
                    neck = new Vector3(0, headYaw.At(t - 0.03f) * 0.35f, headRoll.At(t - 0.02f) * 0.35f),
                    head = new Vector3(headPitch.At(t), headYaw.At(t) * 0.65f + Away(0.08f, 10), headRoll.At(t) * 0.65f + 0.06f * swing.At(t - 0.09f)),
                    expression = smile.At(t),
                    eyeYaw = eyes.At(t),
                };
                f.right = Waver(t, 1);
                // 両手は少し遅れて小さめに。片手のときも、振らない側を止めきらない
                f.left = w.both ? Waver(t - 0.07f, 0.88f) : new ArmFrame { elbowAdd = other.At(t - 0.12f) + 0.5f * breath };
                return f;
            };
        }

        static MotionDef Wave(string id, string name, string expression, WaveStyle w) =>
            Performed("かわいい", id, name, w.Length, expression, Waving(w));

        static IEnumerable<MotionDef> Waves() => new[]
        {
            Wave("wave_hand", "手を振る", "big_smile", new WaveStyle()),
            Wave("wave_small", "小さくかわいく手を振る", "smile", new WaveStyle
            {
                raised = ArmTarget.Angles(24, 55, new Vector3(0.05f, 0.82f, 0.57f), new Vector3(-0.15f, 0, 1)),
                swing = Swing(0.98f, 2.6f, 0, 4, 9, 10, 9, 10, 8, 6, 3), clavicle = 3, chestRoll = -2, hips = 0.018f, headRoll = 11, wrist = 1.6f,
            }),
            Wave("wave_big", "元気に大きく手を振る", "big_smile", new WaveStyle
            {
                raised = ArmTarget.Angles(76, 32, new Vector3(0.06f, 0.97f, 0.22f), new Vector3(-0.1f, 0, 1)),
                swing = Swing(1.04f, 1.8f, 0, 7, 18, 23, 20, 19, 12, 5), clavicle = 14, chestRoll = -6, hips = 0.035f, headRoll = 5, headPitch = -5, end = 3.05f,
            }),
            Wave("wave_shy", "恥ずかしそうに手を振る", "embarrassed", new WaveStyle
            {
                raised = ArmTarget.Angles(18, 62, new Vector3(-0.04f, 0.76f, 0.65f), new Vector3(-0.2f, 0, 1)),
                swing = Swing(1.05f, 2.1f, 0.35f, 8, 16, 13, 11, 14, 7), clavicle = 4, chestRoll = -1.5f, hips = 0.02f, headRoll = 10, headPitch = 6, headYaw = -6,
                end = 3.1f, lower = 1.1f, lookAway = true,
            }),
            Wave("wave_face", "顔の横で手を振る", "smile", new WaveStyle
            {
                raised = ArmTarget.Angles(52, 46, new Vector3(-0.2f, 0.92f, 0.34f), new Vector3(-0.05f, 0, 1)),
                swing = Swing(0.98f, 2.4f, 0, 3, 7, 9, 8, 9, 7, 4), clavicle = 7, headRoll = 10, wrist = 1.5f,
            }),
            Wave("wave_both", "両手で手を振る", "big_smile", new WaveStyle
            {
                raised = ArmTarget.Angles(46, 36, new Vector3(0.14f, 0.93f, 0.34f), new Vector3(-0.1f, 0, 1)),
                swing = Swing(0.98f, 2.0f, 0, 5, 15, 16, 14, 12, 8, 4), both = true, headRoll = 4, headYaw = 0,
            }),
            Wave("wave_turn", "振り返りながら手を振る", "smile", new WaveStyle
            {
                swing = Swing(0.98f, 2.0f, 0, 4, 13, 14, 12, 11, 7, 3), turn = 1, delay = 0.45f, headRoll = 6,
            }),
            Wave("wave_farewell", "別れ際に手を振る", "gentle", new WaveStyle
            {
                swing = new float[] { 0.86f, 0, 0.98f, -4, 1.22f, 16, 1.52f, -17, 1.84f, 14, 2.18f, -12, 2.56f, 9, 2.96f, -6, 3.34f, 0 },
                end = 3.65f, lower = 1.3f, headRoll = 6, headPitch = 0,
            }),
        };

        // ---- 待機 ----

        sealed class IdleStyle
        {
            public string pose = PoseLibrary.MotionBase;
            public float length = 10;
            public int breaths = 3;                 // 1周の呼吸の回数
            public float breath = 1;
            public float[] shift;                   // 時刻, 腰の左右(脚の長さ比)
            public float[] yaw, pitch, roll;        // 頭の向きの上乗せ
            public float[] eyes;                    // 目だけの左右
            public float[] lift;                    // 腰の上下(脚の長さ比)
            public float elbowL = 3, elbowR = 8;    // 垂らした腕の曲げ
            public bool free = true;                // 腕が体に触れていない(呼吸と揺れを腕にも伝える)
        }

        /// <summary>吸う4割、吐く6割。0..1で、切れ目なく繰り返す。</summary>
        static float Breathing(float phase)
        {
            var p = Mathf.Repeat(phase, 1);
            return p < 0.4f ? Mathf.SmoothStep(0, 1, p / 0.4f) : Mathf.SmoothStep(1, 0, (p - 0.4f) / 0.6f);
        }

        static MotionDef Idle(string id, string name, string expression, IdleStyle s)
        {
            var still = C(0, 0, s.length, 0);
            Curve1 Or(float[] keys) => keys != null ? new Curve1(keys) : still;
            var shift = Or(s.shift); var yaw = Or(s.yaw); var pitch = Or(s.pitch); var roll = Or(s.roll); var eyes = Or(s.eyes); var lift = Or(s.lift);
            return Performed("待機", id, name, s.length, expression, (t, raw) =>
            {
                var phase = t / s.length * s.breaths;
                var b = Breathing(phase) * s.breath;
                var late = Breathing(phase - 0.04f) * s.breath;
                var x = shift.At(t);
                var f = new PerformanceFrame
                {
                    basePose = s.pose,
                    hipsOffset = new Vector3(x, -0.004f - 0.15f * Mathf.Abs(x) + lift.At(t), 0),
                    hips = new Vector3(0, 0, 100 * x),
                    spine = new Vector3(-0.4f * b, 0, -60 * shift.At(t - 0.12f)),
                    chest = new Vector3(-1.1f * b, 0.25f * yaw.At(t - 0.18f), -25 * shift.At(t - 0.18f)),
                    neck = new Vector3(0.5f * b, 0.35f * yaw.At(t - 0.04f), 0.35f * roll.At(t - 0.04f)),
                    head = new Vector3(pitch.At(t), 0.65f * yaw.At(t), 0.65f * roll.At(t) - 15 * shift.At(t - 0.3f)),
                    // 目が先に動き、頭が追いつくと正面に戻る
                    eyeYaw = eyes.At(t) + 1.2f * (yaw.At(Mathf.Min(s.length, t + 0.1f)) - yaw.At(t)),
                };
                if (s.free)
                {
                    f.left = new ArmFrame { elbowAdd = s.elbowL + 1.6f * late - 40 * shift.At(t - 0.35f), clavicleUp = 0.9f * late };
                    f.right = new ArmFrame { elbowAdd = s.elbowR + 1.2f * Breathing(phase - 0.07f) * s.breath + 40 * shift.At(t - 0.42f), clavicleUp = 0.8f * late };
                }
                return f;
            });
        }

        static IEnumerable<MotionDef> Idles() => new[]
        {
            Idle("idle", "自然な待機", "smile", new IdleStyle
            {
                shift = new float[] { 0, 0, 2.2f, 0, 3.4f, 0.024f, 6.8f, 0.024f, 8.0f, 0, 10, 0 },
                yaw = new float[] { 0, 0, 1.4f, 0, 1.9f, 6, 3.3f, 6, 3.9f, 0, 10, 0 },
                roll = new float[] { 0, 0, 5.4f, 0, 6.2f, -3, 8.0f, -3, 8.8f, 0, 10, 0 },
            }),
            Idle("idle_relax", "リラックスして立つ", "relieved", new IdleStyle
            {
                pose = "contrapposto", length = 12, breaths = 3, breath = 1.2f, elbowL = 6, elbowR = 0, free = false,
                shift = new float[] { 0, 0, 4.0f, 0, 5.6f, 0.016f, 9.4f, 0.016f, 11.0f, 0, 12, 0 },
                pitch = new float[] { 0, 0, 2.0f, 0, 3.4f, 3, 6.0f, 3, 7.2f, -1, 9.0f, 0, 12, 0 },
                roll = new float[] { 0, 0, 3.0f, 0, 4.2f, 4, 8.0f, 4, 9.4f, 0, 12, 0 },
            }),
            Idle("idle_cute", "かわいい立ち姿", "smile", new IdleStyle
            {
                pose = "hands_back", length = 9, breaths = 3, free = false,
                shift = new float[] { 0, 0, 1.2f, 0.022f, 3.6f, 0.022f, 5.0f, -0.018f, 7.4f, -0.018f, 9, 0 },
                roll = new float[] { 0, 0, 1.5f, 9, 3.5f, 9, 5.3f, -7, 7.4f, -7, 9, 0 },
                lift = new float[] { 0, 0, 3.9f, 0, 4.3f, 0.008f, 4.75f, -0.006f, 5.3f, 0, 9, 0 },
            }),
            Idle("idle_nervous", "少し緊張して立つ", "gentle", new IdleStyle
            {
                pose = "hands_front", length = 8, breaths = 4, breath = 0.9f, free = false,
                shift = new float[] { 0, 0, 1.0f, 0.012f, 2.1f, 0.012f, 2.9f, -0.012f, 4.4f, -0.012f, 5.1f, 0.008f, 6.6f, 0.008f, 8, 0 },
                yaw = new float[] { 0, 0, 2.3f, 0, 2.65f, -9, 3.5f, -9, 3.9f, 0, 5.6f, 0, 5.9f, 6, 6.5f, 6, 6.9f, 0, 8, 0 },
                pitch = new float[] { 0, 3, 3.9f, 3, 4.6f, 6, 5.4f, 3, 8, 3 },
            }),
            Idle("idle_shy", "恥ずかしそうに立つ", "embarrassed", new IdleStyle
            {
                pose = "sleeve_mouth", length = 9, breaths = 3, free = false,
                shift = new float[] { 0, 0, 2.6f, 0, 4.0f, -0.016f, 6.6f, -0.016f, 7.9f, 0, 9, 0 },
                pitch = new float[] { 0, 5, 1.6f, 9, 3.4f, 9, 4.6f, 2, 5.8f, 2, 6.6f, 8, 9, 5 },
                yaw = new float[] { 0, -5, 3.4f, -9, 4.5f, 0, 5.8f, 0, 6.4f, -10, 8.0f, -10, 9, -5 },
                eyes = new float[] { 0, -5, 4.0f, -6, 4.3f, 7, 5.6f, 6, 6.0f, -7, 9, -5 },
            }),
            Idle("idle_energetic", "元気に立つ", "big_smile", new IdleStyle
            {
                pose = "both_hips", length = 8, breaths = 3, free = false,
                shift = new float[] { 0, 0, 0.9f, 0.03f, 2.2f, 0.03f, 3.3f, -0.03f, 4.7f, -0.03f, 5.8f, 0.024f, 6.9f, 0.024f, 8, 0 },
                lift = new float[] { 0, 0, 0.45f, -0.016f, 0.9f, 0, 2.55f, 0, 2.9f, -0.016f, 3.4f, 0, 5.0f, 0, 5.35f, -0.016f, 5.9f, 0, 8, 0 },
                roll = new float[] { 0, 0, 1.1f, 7, 2.4f, 7, 3.5f, -7, 4.9f, -7, 6.0f, 5, 8, 0 },
                pitch = new float[] { 0, -3, 8, -3 },
            }),
            Idle("idle_cool", "クールに立つ", "cool", new IdleStyle
            {
                pose = "arms_crossed", length = 11, breaths = 3, breath = 0.7f, free = false,
                shift = new float[] { 0, 0.02f, 6.0f, 0.02f, 7.6f, 0.008f, 9.4f, 0.008f, 11, 0.02f },
                yaw = new float[] { 0, -10, 3.2f, -10, 3.9f, 0, 7.8f, 0, 9.2f, -10, 11, -10 },
                pitch = new float[] { 0, 2, 3.2f, 2, 3.9f, -3, 7.8f, -3, 9.2f, 2, 11, 2 },
                eyes = new float[] { 0, 0, 2.9f, 0, 3.2f, 6, 3.9f, 0, 11, 0 },
            }),
            Idle("idle_sleepy", "眠そうに立つ", "sleepy", new IdleStyle
            {
                length = 12, breaths = 2, breath = 1.6f, elbowL = 2, elbowR = 4,
                shift = new float[] { 0, 0, 3.0f, 0.01f, 5.4f, 0.022f, 6.2f, -0.004f, 8.5f, -0.012f, 12, 0 },
                pitch = new float[] { 0, 4, 2.5f, 7, 5.3f, 17, 5.85f, -1, 6.6f, 4, 9.5f, 9, 12, 4 },
                roll = new float[] { 0, 0, 3.0f, 4, 5.3f, 10, 5.95f, -2, 7.2f, 0, 10.0f, -5, 12, 0 },
                lift = new float[] { 0, 0, 5.3f, -0.012f, 5.9f, 0.002f, 7.0f, 0, 12, 0 },
            }),
            Idle("idle_model", "モデル立ち", "gentle", new IdleStyle
            {
                pose = "hand_on_hip", length = 10, breaths = 3, breath = 0.6f, free = false,
                shift = new float[] { 0, 0, 3.6f, 0, 4.7f, -0.022f, 8.2f, -0.022f, 9.3f, 0, 10, 0 },
                yaw = new float[] { 0, 0, 3.8f, 0, 4.8f, -11, 8.0f, -11, 9.0f, 0, 10, 0 },
                pitch = new float[] { 0, -2, 4.8f, -5, 8.0f, -5, 9.0f, -2, 10, -2 },
                eyes = new float[] { 0, 0, 5.0f, 0, 5.25f, 7, 8.0f, 7, 8.3f, 0, 10, 0 },
            }),
            Idle("idle_camera", "カメラを意識して立つ", "smile", new IdleStyle
            {
                pose = "diagonal", length = 9, breaths = 3, free = false,
                shift = new float[] { 0, 0, 2.0f, 0, 3.0f, 0.018f, 6.6f, 0.018f, 7.8f, 0, 9, 0 },
                yaw = new float[] { 0, -12, 1.8f, -12, 2.4f, 5, 6.4f, 5, 7.4f, -12, 9, -12 },
                roll = new float[] { 0, 0, 2.3f, 0, 3.0f, 10, 5.8f, 8, 6.6f, 0, 9, 0 },
                pitch = new float[] { 0, 2, 2.4f, -1, 6.4f, -1, 7.4f, 2, 9, 2 },
                eyes = new float[] { 0, -4, 1.5f, -4, 1.75f, 3, 2.6f, 0, 6.9f, 0, 7.3f, -4, 9, -4 },
            }),
        };

        /// <summary>演技として作ったモーション。同じIDの旧モーションはこれに置き換わっている。</summary>
        static IEnumerable<MotionDef> Performances()
        {
            foreach (var m in Idles()) yield return m;
            foreach (var m in Waves()) yield return m;
            foreach (var m in Gestures()) yield return m;
        }
    }
}

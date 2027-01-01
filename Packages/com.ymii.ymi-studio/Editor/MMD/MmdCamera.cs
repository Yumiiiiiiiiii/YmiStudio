using System;
using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>Adjusted はアバター向けの補正をかける。Original は VMD の値のまま(長さの単位換算だけ行う)。</summary>
    public enum MmdCameraMode { Adjusted = 0, Original = 1 }

    /// <summary>カメラVMDと、その上に重ねる補正。元のデータは変えない。</summary>
    [Serializable]
    public class MmdCameraSettings
    {
        public string path = "";                 // 空なら使わない
        public bool enabled = true;
        public MmdCameraMode mode;
        public float offsetSeconds;              // VMDの開始をずらす
        public float scale;                      // 1 MMD単位の長さ(m)。0 はアバターの脚の長さから決める
        public float height;                     // 上下の補正(m)
        public float distance = 1f;              // 距離の倍率
        public float fov = 1f;                   // 画角の倍率
        public Vector3 offset;                   // カメラと注視点をまとめてずらす(m)
        public Vector3 targetOffset;             // 注視点だけをずらす(m)
        public float smoothing;                  // 秒
        public bool keepAboveFloor = true;
        public float minDistance = 0.25f;        // 顔にめり込まない最短距離(m)
        public bool fitVertical = true;          // 縦動画では距離を離して左右が切れないようにする
    }

    public static class MmdCamera
    {
        public const float DefaultScale = 0.08f;

        public struct View
        {
            public Vector3 position, euler;
            public float fov;            // 縦の画角(度)
            public bool orthographic;
            public float orthoSize;      // 平行投影のときの縦の半分(m)。MMDの見え方の近似
        }

        struct Sample { public Vector3 target, angles; public float distance, fov; public bool orthographic; }

        static Sample At(VmdMotion motion, float frame)
        {
            var k = MmdCurve.Camera(motion.cameras, frame);
            return new Sample { target = k.target, angles = k.angles, distance = k.distance, fov = k.fov, orthographic = k.orthographic };
        }

        /// <summary>カット(隣り合うフレームのキー)をまたがない範囲で平均する。</summary>
        static Sample Smoothed(VmdMotion motion, float frame, float window)
        {
            if (window <= 0) return At(motion, frame);
            var keys = motion.cameras;
            float low = 0, high = float.MaxValue;
            for (int i = 1; i < keys.Count; i++)
            {
                if (keys[i].frame - keys[i - 1].frame > 1) continue;
                if (keys[i].frame <= frame) low = Mathf.Max(low, keys[i].frame);
                else { high = keys[i - 1].frame; break; }
            }
            var sum = new Sample();
            const int N = 8;
            for (int i = 0; i <= N; i++)
            {
                var f = Mathf.Clamp(frame + (i / (float)N - 0.5f) * window, low, Mathf.Max(low, high));
                var s = At(motion, f);
                sum.target += s.target; sum.angles += s.angles; sum.distance += s.distance; sum.fov += s.fov; sum.orthographic = s.orthographic;
            }
            sum.target /= N + 1; sum.angles /= N + 1; sum.distance /= N + 1; sum.fov /= N + 1;
            return sum;
        }

        public static View? Evaluate(VmdMotion motion, MmdCameraSettings s, double seconds, float avatarScale, float aspect)
        {
            if (motion == null || motion.cameras.Count == 0) return null;
            if (s.mode == MmdCameraMode.Original)
                s = new MmdCameraSettings
                {
                    mode = s.mode, scale = s.scale, offsetSeconds = s.offsetSeconds,
                    keepAboveFloor = false, minDistance = 0, fitVertical = false,
                };
            var frame = Mathf.Max(0, (float)((seconds + s.offsetSeconds) * VmdMotion.Fps));
            var k = Smoothed(motion, frame, s.smoothing * VmdMotion.Fps);
            var scale = s.scale > 0 ? s.scale : avatarScale > 0 ? avatarScale : DefaultScale;

            var turn = Quaternion.Euler(-k.angles.x * Mathf.Rad2Deg, -k.angles.y * Mathf.Rad2Deg, -k.angles.z * Mathf.Rad2Deg);
            var distance = k.distance;
            var fov = Mathf.Clamp(k.fov * s.fov, 1, s.mode == MmdCameraMode.Original ? 170 : 120);
            // 目の位置と向きをMMD座標で作ってからUnityへ180度回す
            var rotation = Quaternion.Euler(0, 180, 0) * turn;
            var target = MmdRetarget.Convert(k.target) * scale + s.offset + s.targetOffset + Vector3.up * s.height;
            var offset = turn * new Vector3(0, 0, distance);
            var arm = MmdRetarget.Convert(offset) * scale * s.distance;
            if (s.fitVertical && aspect < 1) arm *= Mathf.Clamp(1 / Mathf.Max(0.5f, aspect * 1.45f), 1, 1.6f);
            if (arm.magnitude > 1e-4f && arm.magnitude < s.minDistance) arm = arm.normalized * s.minDistance;
            var position = target + arm - s.targetOffset;
            // 注視点をずらしたときは、位置はそのままで向きを合わせる
            if (s.targetOffset != Vector3.zero && (target - position).sqrMagnitude > 1e-6f)
                rotation = Quaternion.LookRotation(target - position, rotation * Vector3.up);
            if (s.keepAboveFloor) position.y = Mathf.Max(0.05f, position.y);
            return new View { position = position, euler = rotation.eulerAngles, fov = fov, orthographic = k.orthographic,
                orthoSize = Mathf.Max(0.01f, Mathf.Abs(distance) * scale * Mathf.Tan(fov * Mathf.Deg2Rad * 0.5f)) };
        }

        /// <summary>縦の画角から、このスタジオの焦点距離(センサー基準)へ換算する。</summary>
        public static float FocalLength(float fov, float aspect) =>
            (aspect < 1 ? 18f : 12f) / Mathf.Tan(fov * Mathf.Deg2Rad * 0.5f);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>モーションの数値検査。揺れ物や自動の細かい動きを含まない、姿勢そのものを調べる。</summary>
    public static class MotionAnalysis
    {
        public const int Rate = 120;

        public sealed class Joint { public string bone; public float maxSpeed, maxAcceleration, rmsJerk, peakSpeedTime; }

        public sealed class Report
        {
            public string id;
            public float seconds;
            public List<Joint> joints = new List<Joint>();
            public int synchronizedStops;            // 胴・上腕・前腕・手・頭のうち3つ以上が同時に止まった回数(最初と最後を除く)
            public float footSlideMm, floorPenetrationMm, boneLengthChangePercent, loopRotationGapDegrees;
            public List<float[]> rightWrist = new List<float[]>(), leftWrist = new List<float[]>(), head = new List<float[]>();   // [秒, x, y, z] 0.1秒ごと
        }

        static readonly HumanBodyBones[] Watched =
        {
            HumanBodyBones.Chest, HumanBodyBones.Head,
            HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
        };

        /// <summary>2つの回転の間の角度。Quaternion.Angle は小さい角度を0に丸めるので使わない。</summary>
        static float Degrees(Quaternion a, Quaternion b)
        {
            var d = Quaternion.Inverse(a) * b;
            return 2 * Mathf.Atan2(new Vector3(d.x, d.y, d.z).magnitude, Mathf.Abs(d.w)) * Mathf.Rad2Deg;
        }

        public static Report Run(AvatarRig rig, ActorState actor, MotionDef motion)
        {
            var before = BoneSnapshot.Take(rig);
            var samples = Mathf.CeilToInt(motion.length * Rate) + 1;
            var bones = Watched.Where(b => rig.Bone(b) != null).ToArray();
            var rotations = new Quaternion[samples][];
            var feet = new Vector3[samples][];
            var report = new Report { id = motion.id, seconds = motion.length };
            float Length(HumanBodyBones a, HumanBodyBones b) => Vector3.Distance(rig.Bone(a).position, rig.Bone(b).position);
            float upper = 0, fore = 0, floor = 0;
            for (int i = 0; i < samples; i++)
            {
                var t = Mathf.Min(motion.length, i / (float)Rate);
                var state = JsonUtility.FromJson<ActorState>(JsonUtility.ToJson(actor));
                MotionLibrary.Apply(rig, state, motion.id, t, false);
                rotations[i] = bones.Select(b => rig.Bone(b).rotation).ToArray();
                var l = rig.Bone(HumanBodyBones.LeftFoot).position; var r = rig.Bone(HumanBodyBones.RightFoot).position;
                feet[i] = new[] { l, r };
                var u = Length(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm);
                var f = Length(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
                if (i == 0) { upper = u; fore = f; floor = Mathf.Min(l.y, r.y); }
                report.boneLengthChangePercent = Mathf.Max(report.boneLengthChangePercent, Mathf.Abs(u - upper) / upper * 100, Mathf.Abs(f - fore) / fore * 100);
                report.floorPenetrationMm = Mathf.Max(report.floorPenetrationMm, (floor - Mathf.Min(l.y, r.y)) * 1000);
                if (i % (Rate / 10) != 0) continue;
                float[] P(HumanBodyBones b) { var p = rig.Bone(b).position - state.position; return new[] { t, p.x, p.y, p.z }; }
                report.rightWrist.Add(P(HumanBodyBones.RightHand));
                report.leftWrist.Add(P(HumanBodyBones.LeftHand));
                report.head.Add(P(HumanBodyBones.Head));
            }
            // 足の滑り: 接地している(床の近くにある)間の水平移動
            for (int side = 0; side < 2; side++)
            {
                var slide = 0f;
                for (int i = 1; i < samples; i++)
                {
                    if (feet[i][side].y > floor + 0.01f) continue;
                    var d = feet[i][side] - feet[i - 1][side];
                    slide += new Vector2(d.x, d.z).magnitude;
                }
                report.footSlideMm = Mathf.Max(report.footSlideMm, slide * 1000);
            }
            var speeds = new float[bones.Length][];
            for (int b = 0; b < bones.Length; b++)
            {
                var speed = speeds[b] = new float[samples];
                for (int i = 1; i < samples; i++) speed[i] = Degrees(rotations[i - 1][b], rotations[i][b]) * Rate;
                var acceleration = new float[samples];
                for (int i = 2; i < samples; i++) acceleration[i] = (speed[i] - speed[i - 1]) * Rate;
                double jerk = 0;
                for (int i = 3; i < samples; i++) { var j = (acceleration[i] - acceleration[i - 1]) * Rate; jerk += (double)j * j; }
                var peak = Array.IndexOf(speed, speed.Max());
                report.joints.Add(new Joint
                {
                    bone = bones[b].ToString(), maxSpeed = speed.Max(), maxAcceleration = acceleration.Max(Mathf.Abs),
                    rmsJerk = (float)Math.Sqrt(jerk / Math.Max(1, samples - 3)), peakSpeedTime = peak / (float)Rate,
                });
                report.loopRotationGapDegrees = Mathf.Max(report.loopRotationGapDegrees, Degrees(rotations[0][b], rotations[samples - 1][b]));
            }
            // 同時停止: 体の主な部分(大きく動く側の腕)が3つ以上、同じ瞬間に止まる
            float Travel(HumanBodyBones b) { var i = Array.IndexOf(bones, b); return i < 0 ? 0 : speeds[i].Sum(); }
            var right = Travel(HumanBodyBones.RightLowerArm) >= Travel(HumanBodyBones.LeftLowerArm);
            var main = new[]
            {
                HumanBodyBones.Chest, HumanBodyBones.Head,
                right ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm,
                right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm,
                right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand,
            }.Select(b => Array.IndexOf(bones, b)).Where(i => i >= 0).ToArray();
            var stopped = false;
            for (int i = Rate / 2; i < samples - Rate / 2; i++)
            {
                var still = main.Count(b => speeds[b][i] < 3f) >= 3;
                if (still && !stopped) report.synchronizedStops++;
                stopped = still;
            }
            BoneSnapshot.Blend(rig, before, before, 0, false); // 調べる前の姿勢に戻す
            return report;
        }
    }
}

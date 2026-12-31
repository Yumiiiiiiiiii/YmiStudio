using System;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public enum GazeMode { Camera, Partner, Pose, Point }
    public enum Limb { LeftHand, RightHand, Body }

    /// <summary>相手の体の接触先。Meet* は2人の手を中間で合わせる。</summary>
    public enum BodyPoint
    {
        LeftHand, RightHand, LeftShoulder, RightShoulder, LeftUpperArm, RightUpperArm, LeftForearm, RightForearm,
        HeadTop, LeftCheek, RightCheek, Forehead, BackUpper, LeftWaist, RightWaist, Chest, Knees, MeetLeft, MeetRight
    }

    /// <summary>接触の指定。actor の手(または体全体)を、もう一人の point へ合わせる。</summary>
    [Serializable]
    public class Contact
    {
        public int actor;
        public Limb limb;
        public BodyPoint point;
        public Vector3 offset;          // 相手の向きを基準にした右・上・前(相手の頭の大きさ単位)
        public float weight = 1f;       // 追従の強さ
        public float tolerance = 0.03f; // これ以内の残りは接触とみなす(m)
        public bool locked;             // true: 位置を固定して追従しない
        public Vector3 world;
        public string pose = "";        // この人物のポーズを変えたら無効になる

        public bool Active(ShotState s) => actor >= 0 && actor < 2 && s.actors.Count > 1 && (pose.Length == 0 || s.actors[actor].poseId == pose);
    }

    public static class BodyPointExtensions
    {
        public static bool IsHead(this BodyPoint p) => p == BodyPoint.HeadTop || p == BodyPoint.LeftCheek || p == BodyPoint.RightCheek || p == BodyPoint.Forehead;
    }
}

using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>動画の描画中に、姿勢・表情・揺れ物の解き方を差し替える。</summary>
    public interface IFrameDriver
    {
        void Pose(int actor, AvatarRig rig, ActorState state);
        /// <summary>通常の表情を適用した後に呼ぶ。</summary>
        void Face(int actor, AvatarRig rig, ActorState state);
        void Physics(int actor, AvatarRig rig);
    }
}

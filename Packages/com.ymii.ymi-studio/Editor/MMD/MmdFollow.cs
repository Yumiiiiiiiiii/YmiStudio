using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>カメラVMDが無いときに、踊りの移動へカメラを追従させるための腰の水平移動。</summary>
    public static class MmdFollow
    {
        /// <summary>前後この秒数を平均して、細かいステップではカメラが揺れないようにする。</summary>
        public const float Window = 1.5f;

        /// <summary>
        /// interval 秒ごとの、ならした腰の水平移動(ワールド、m)。scale はMMD単位からmへの倍率。
        /// リターゲットと同じく、左右の脚の付け根の中点の移動を使う。
        /// </summary>
        public static Vector3[] Path(VmdMotion motion, MmdSkeleton skeleton, MmdSettings s, bool mirror, float yaw, float scale, float seconds, float interval)
        {
            var count = Mathf.Max(2, Mathf.CeilToInt(seconds / interval) + 1);
            var raw = new Vector3[count];
            var turn = Quaternion.Euler(0, yaw, 0);
            for (int i = 0; i < count; i++)
            {
                var pose = MmdPose.Evaluate(skeleton, motion, i * interval * VmdMotion.Fps, mirror, s.ikMode);
                Vector3 Offset(string name) => MmdRetarget.Convert(pose.Position(name) - skeleton.Rest(name)) * scale;
                var move = (Offset("左足") + Offset("右足")) * 0.5f;
                if (!s.rootMotion) move -= Offset("センター");
                move.y = 0;
                raw[i] = turn * move;
            }
            var half = Mathf.Max(0, Mathf.RoundToInt(Window / interval));
            var result = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                var sum = Vector3.zero;
                // 端では窓を左右対称に縮め、止まる前の遅れが出ないようにする
                var reach = Mathf.Min(half, Mathf.Min(i, count - 1 - i));
                for (int k = -reach; k <= reach; k++) sum += raw[i + k];
                result[i] = sum / (reach * 2 + 1);
            }
            return result;
        }
    }
}

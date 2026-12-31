using System;
using System.Collections.Generic;
using System.Linq;

namespace Ymi.PhotoStudio
{
    /// <summary>テーマに合うプリセットを土台に、相性の良い要素だけを組み替える。外部サービスは使わない。</summary>
    public static class AutoShoot
    {
        public static readonly string[] Themes = { "かわいい", "かっこいい", "幻想的", "自然体", "エモい", "透明感", "清楚", "ダーク", "サイバー", "日常", "季節", "SNSアイコン", "BOOTH" };
        public static readonly string[] Parts = { "pose", "expression", "background", "lighting", "camera", "filter" };

        public static List<ShotState> Generate(ShotState current, string theme, ICollection<string> locked, int count, int seed)
        {
            var random = new Random(seed);
            T Pick<T>(IList<T> list) => list[random.Next(list.Count)];

            var matches = ShotPresets.All.Where(p => p.tags.Contains(theme)).ToList();
            if (matches.Count == 0) matches = ShotPresets.All;
            var bases = matches.OrderBy(_ => random.Next()).ToList();
            var icon = theme == "SNSアイコン";
            var booth = theme == "BOOTH";
            var results = new List<ShotState>();

            for (int i = 0; i < count; i++)
            {
                var preset = bases[i % bases.Count];
                var state = current.Clone();
                preset.Apply(state);

                // 一部を入れ替えて候補の幅を広げる。背景と照明・色味は土台の組を保つ
                var poses = PoseLibrary.All.Where(p => p.tags.Contains(theme) && p.seatHeight < 0 && p.category != "座り").ToList();
                var seated = PoseLibrary.Get(preset.pose).seatHeight >= 0;
                if (!seated && !booth && poses.Count > 0 && (i >= bases.Count || random.NextDouble() < 0.6))
                {
                    var pose = Pick(poses);
                    ShotPresets.SetPose(state.actors[0], pose.id);
                    state.actors[0].expressionId = pose.expression;
                    if (!icon) Framing.ApplyPreset(state.camera, pose.framing);
                }
                var expressions = ExpressionLibrary.All.Where(e => e.tags.Contains(theme)).ToList();
                if (expressions.Count > 0 && random.NextDouble() < 0.5) state.actors[0].expressionId = Pick(expressions).id;
                state.actors[0].mirror = random.NextDouble() < 0.4;
                if (state.actors[0].mirror) state.camera.yaw = -state.camera.yaw;

                Keep(current, state, locked);
                results.Add(state);
            }
            return results;
        }

        static void Keep(ShotState from, ShotState to, ICollection<string> locked)
        {
            var src = from.Clone();
            var a = src.actors[0];
            var b = to.actors[0];
            if (locked.Contains("pose"))
            {
                b.poseId = a.poseId; b.userPose = a.userPose; b.clipPath = a.clipPath; b.clipTime = a.clipTime;
                b.mirror = a.mirror; b.props = a.props; b.handLeft = a.handLeft; b.handRight = a.handRight;
                b.boneOffsets = a.boneOffsets;
                b.handLeftOffset = a.handLeftOffset; b.handRightOffset = a.handRightOffset;
            }
            if (locked.Contains("expression")) { b.expressionId = a.expressionId; b.shapes = a.shapes; b.expressionWeight = a.expressionWeight; }
            if (locked.Contains("background")) to.background = src.background;
            if (locked.Contains("lighting")) to.lighting = src.lighting;
            if (locked.Contains("camera")) to.camera = src.camera;
            if (locked.Contains("filter")) to.post = src.post;
        }
    }
}

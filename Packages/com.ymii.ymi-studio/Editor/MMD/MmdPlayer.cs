using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>写真と動画の共通の入口。ActorState の poseId が "mmd" のときに使う。</summary>
    public static class MmdPlayer
    {
        public const string PoseId = "mmd";

        /// <summary>プロジェクトが参照するMMDファイルの更新状態。出力の再開判定に含める。</summary>
        public static string FileStamps(VideoProject p)
        {
            var paths = p.clips.Where(c => c.kind == PoseId && c.mmd != null)
                .SelectMany(c => new[] { c.id, c.mmd.facePath, c.mmd.lipPath, c.mmd.sourceModel }).Append(p.mmdCamera?.path).Append(p.mmdLight);
            var avatars = System.IO.Directory.Exists(MmdMapping.Folder) ? System.IO.Directory.GetFiles(MmdMapping.Folder, "*.json") : new string[0];
            return string.Join("|", paths.Concat(avatars).Where(x => !string.IsNullOrEmpty(x)).Select(x => x + ":" + MmdLibrary.Stamp(x)));
        }

        static string AvatarName(AvatarRig rig) => rig.Source != null ? rig.Source.name : "avatar";

        public static void Pose(AvatarRig rig, ActorState actor)
        {
            var motion = MmdLibrary.TryLoad(actor.clipPath);
            // 指の初期姿勢の軸は、動かす前に測る
            var hand = new PoseSolver.HandRest(rig);
            MmdRetarget.Apply(rig, motion, actor.mmd, actor.clipTime, actor.mirror, MmdMapping.Load(AvatarName(rig)));
            if (motion == null || !motion.HasBones || !actor.mmd.relaxedHands) return;
            // 指のキーが1つもない側は、伸びきった指のままにせず脱力した手にする
            foreach (var right in new[] { false, true })
            {
                var side = right != actor.mirror ? "右" : "左";
                if (!motion.bones.Keys.Any(k => k.StartsWith(side) && k.Contains("指"))) hand.Shape(rig, right, "relaxed");
            }
        }

        /// <summary>本体・表情・リップの順。後のファイルが同じ名前のモーフを置き換える。</summary>
        public static List<VmdMotion> Motions(string body, MmdSettings s) =>
            new[] { body, s.facePath, s.lipPath }.Select(MmdLibrary.TryLoad).Where(m => m != null).ToList();

        public static bool HasMorphs(string body, MmdSettings s) => Motions(body, s).Any(m => m.HasMorphs);

        public static bool HasMouth(string body, MmdSettings s) =>
            Motions(body, s).Any(m => new[] { "あ", "い", "う", "え", "お" }.Any(m.morphs.ContainsKey));

        public static void Face(AvatarRig rig, ActorState actor) =>
            MmdMorph.Apply(rig, Motions(actor.clipPath, actor.mmd), actor.clipTime, actor.mmd.morphStrength, actor.mirror, MmdMapping.Load(AvatarName(rig)));

        /// <summary>長さ(秒)。本体・表情・リップのうち一番長いもの。</summary>
        public static float Seconds(string body, MmdSettings s) => Motions(body, s).Select(m => m.Seconds).DefaultIfEmpty(0).Max();
    }
}

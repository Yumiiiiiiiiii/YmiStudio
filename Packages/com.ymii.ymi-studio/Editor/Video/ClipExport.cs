using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>タイムラインの体の動きを Humanoid の AnimationClip に焼き込む。必ず新しいファイルに書く。</summary>
    public static class ClipExport
    {
        public const string Folder = "Assets/YmiVideoExports";

        static string Property(string muscle)
        {
            var m = Regex.Match(muscle, @"^(Left|Right) (Thumb|Index|Middle|Ring|Little) (.+)$");
            return m.Success ? $"{m.Groups[1]}Hand.{m.Groups[2]}.{m.Groups[3]}" : muscle;
        }

        public static string Export(VideoEngine engine, int actor, string name)
        {
            var p = engine.Project;
            var muscles = HumanTrait.MuscleName;
            var curves = Enumerable.Range(0, muscles.Length + 7).Select(_ => new AnimationCurve()).ToArray();
            for (int f = 0; f <= p.frames; f++)
            {
                engine.Prepare(Mathf.Min(f, p.frames - 1));
                engine.Session.Solve();
                if (actor >= engine.Session.Rigs.Count) return null;
                var rig = engine.Session.Rigs[actor];
                var pose = PoseSolver.Capture(rig);
                var state = engine.Session.State.actors[actor];
                var time = (float)p.Time(f);
                var q = rig.Root.transform.rotation * pose.bodyRotation;
                var position = rig.Root.transform.rotation * pose.bodyPosition
                    + rig.Root.transform.position / Mathf.Max(0.01f, rig.Animator.humanScale);
                var root = new[] { position.x, position.y, position.z, q.x, q.y, q.z, q.w };
                for (int i = 0; i < 7; i++) curves[muscles.Length + i].AddKey(time, root[i]);
                for (int i = 0; i < muscles.Length && i < pose.muscles.Length; i++) curves[i].AddKey(time, pose.muscles[i]);
            }
            var clip = new AnimationClip { frameRate = (float)p.Fps };
            for (int i = 0; i < muscles.Length; i++) clip.SetCurve("", typeof(Animator), Property(muscles[i]), curves[i]);
            var names = new[] { "RootT.x", "RootT.y", "RootT.z", "RootQ.x", "RootQ.y", "RootQ.z", "RootQ.w" };
            for (int i = 0; i < 7; i++) clip.SetCurve("", typeof(Animator), names[i], curves[muscles.Length + i]);
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "YmiVideoExports");
            foreach (var c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            var path = AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{name}.anim");
            AssetDatabase.CreateAsset(clip, path);
            AssetDatabase.SaveAssetIfDirty(clip);
            return path;
        }
    }
}

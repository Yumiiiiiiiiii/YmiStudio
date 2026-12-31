using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public enum PresetKind { Set, Pose, Expression, Hand, Camera, Lighting, Filter, Background, Props }

    [Serializable]
    public class UserPreset
    {
        public int version = 1;
        public string name;
        public PresetKind kind;
        public bool favorite;
        public string tags = "";
        public string avatar = "";        // アバター固有(BlendShape等)の場合の目印
        public ShotState state;
        [NonSerialized] public string path;

        /// <summary>種類に対応する部分だけを現在の状態へ反映する。</summary>
        public void ApplyTo(ShotState target, int actorIndex = 0)
        {
            var src = state.Clone();
            var a = src.actors[0];
            var t = target.actors[Mathf.Clamp(actorIndex, 0, target.actors.Count - 1)];
            switch (kind)
            {
                case PresetKind.Set:
                    for (int i = 0; i < target.actors.Count && i < src.actors.Count; i++) target.actors[i] = src.actors[i];
                    target.background = src.background; target.lighting = src.lighting; target.camera = src.camera; target.post = src.post;
                    target.shadow = src.shadow; target.face = src.face; target.wind = src.wind;
                    break;
                case PresetKind.Pose:
                    t.poseId = a.poseId; t.userPose = a.userPose; t.mirror = a.mirror; t.clipPath = a.clipPath; t.clipTime = a.clipTime;
                    t.boneOffsets = a.boneOffsets;
                    t.handLeftOffset = a.handLeftOffset; t.handRightOffset = a.handRightOffset;
                    t.footLeftOffset = a.footLeftOffset; t.footRightOffset = a.footRightOffset;
                    break;
                case PresetKind.Expression: t.expressionId = a.expressionId; t.expressionWeight = a.expressionWeight; t.shapes = a.shapes; break;
                case PresetKind.Hand: t.handLeft = a.handLeft; t.handRight = a.handRight; break;
                case PresetKind.Camera: target.camera = src.camera; break;
                case PresetKind.Lighting: target.lighting = src.lighting; break;
                case PresetKind.Filter: target.post = src.post; break;
                case PresetKind.Background: target.background = src.background; break;
                case PresetKind.Props: t.props = a.props; break;
            }
        }
    }

    public static class UserStore
    {
        public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
        public static string Root => Path.Combine(ProjectRoot, "YmiPhotoStudioData");
        static string Folder => Path.Combine(Root, "presets");

        static string SafeName(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Trim().TrimEnd('.');
            return string.IsNullOrEmpty(name) ? "preset" : name;
        }

        static string Unique(string name)
        {
            var path = Path.Combine(Folder, SafeName(name) + ".json");
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(Folder, $"{SafeName(name)} ({i}).json");
            return path;
        }

        public static void Write(UserPreset preset)
        {
            Directory.CreateDirectory(Folder);
            if (string.IsNullOrEmpty(preset.path)) preset.path = Unique(preset.name);
            var temp = preset.path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(preset, true));
            if (File.Exists(preset.path)) File.Replace(temp, preset.path, null);
            else File.Move(temp, preset.path);
        }

        public static UserPreset Read(string path)
        {
            try
            {
                var preset = JsonUtility.FromJson<UserPreset>(File.ReadAllText(path));
                if (preset?.state == null || preset.state.actors.Count == 0) return null;
                preset.path = path;
                return preset;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Ymi Photo Studio] プリセットを読めませんでした: {path} ({e.Message})");
                return null;
            }
        }

        public static List<UserPreset> All() =>
            Directory.Exists(Folder)
                ? Directory.GetFiles(Folder, "*.json").Select(Read).Where(p => p != null)
                    .OrderByDescending(p => p.favorite).ThenBy(p => p.name).ToList()
                : new List<UserPreset>();

        public static void Delete(UserPreset p) { if (File.Exists(p.path)) File.Delete(p.path); }

        public static UserPreset Duplicate(UserPreset p)
        {
            var copy = Read(p.path);
            copy.name += " コピー";
            copy.path = null;
            Write(copy);
            return copy;
        }

        public static void Rename(UserPreset p, string name)
        {
            var old = p.path;
            p.name = name;
            p.path = null;
            Write(p);
            if (File.Exists(old)) File.Delete(old);
        }

        public static UserPreset Import(string file)
        {
            var preset = Read(file);
            if (preset == null) return null;
            preset.path = null;
            Write(preset);
            return preset;
        }
    }
}

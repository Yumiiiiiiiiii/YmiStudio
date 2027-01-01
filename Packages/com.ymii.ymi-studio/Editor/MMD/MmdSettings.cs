using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>MMDモーションの適用設定。クリップ(動画)と ActorState(写真)に保存する。</summary>
    [Serializable]
    public class MmdSettings
    {
        public string facePath = "", lipPath = "";   // 表情・リップの追加VMD
        public string sourceModel = "";              // 元モデルのPMX/PMD(空なら標準比率の骨格)
        public float armAngle = 37f;                 // 元モデルの腕の下がり(度)
        public float motionScale = 1f;               // 移動量の倍率(1 = 脚の長さに合わせる)
        public float height;                         // 高さの手動補正(m)
        public int ikMode;                           // 0=自動 1=IK 2=FK
        public bool rootMotion = true;
        public bool footLock = true;                 // 接地中の足の小さなずれを止める
        public bool ground = true;                   // 足首を床より下げない
        public bool armAvoid = true;                 // 手が胴や頭に入ったら腕を外へ
        public float armSpread;                      // 腕を外側へ開く角度(度)
        public bool limitJoints = true;              // 肩・首・頭の回り過ぎを抑える
        public float morphStrength = 1f;
        public bool relaxedHands = true;             // 指のキーがない手は、脱力した形にする
    }

    [Serializable] public class MorphTarget { public string shape; public float weight = 1f; }
    [Serializable] public class MorphEntry { public string morph; public bool add = true; public int priority; public List<MorphTarget> targets = new List<MorphTarget>(); }
    [Serializable] public class BoneEntry { public string human; public string mmd; }

    /// <summary>アバターごとの対応表。パッケージではなくプロジェクト直下に保存し、更新で消えないようにする。</summary>
    [Serializable]
    public class MmdMapping
    {
        public List<BoneEntry> bones = new List<BoneEntry>();     // 既定から変えたものだけ
        public List<MorphEntry> morphs = new List<MorphEntry>();  // 手動で指定したものだけ

        public static string Folder => Path.Combine(Path.GetDirectoryName(Application.dataPath), "YmiPhotoStudioData", "mmd");

        public static string PathFor(string avatar)
        {
            // MAを反映した複製は、元のアバターの対応表を使う
            if (avatar != null && avatar.EndsWith(AvatarBake.Suffix)) avatar = avatar.Substring(0, avatar.Length - AvatarBake.Suffix.Length);
            var name = new string((avatar ?? "avatar").Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == '.' ? '_' : c).ToArray());
            return Path.Combine(Folder, name + ".json");
        }

        static readonly Dictionary<string, (DateTime time, MmdMapping map)> cache = new Dictionary<string, (DateTime, MmdMapping)>();

        public static MmdMapping Load(string avatar)
        {
            var path = PathFor(avatar);
            var time = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : default;
            if (cache.TryGetValue(path, out var hit) && hit.time == time) return hit.map;
            MmdMapping map = null;
            if (time != default)
            {
                try { map = JsonUtility.FromJson<MmdMapping>(File.ReadAllText(path)); }
                catch (Exception e) { Debug.LogWarning("[Ymi Studio] MMD対応表を読めませんでした: " + e.Message); }
            }
            map = map ?? new MmdMapping();
            cache[path] = (time, map);
            return map;
        }

        public void Save(string avatar)
        {
            Directory.CreateDirectory(Folder);
            var path = PathFor(avatar);
            File.WriteAllText(path, JsonUtility.ToJson(this, true));
            cache.Remove(path);
        }
    }

    /// <summary>読み込んだモーションと骨格のキャッシュ。ファイルが変わると読み直す。</summary>
    public static class MmdLibrary
    {
        static readonly Dictionary<string, (long stamp, VmdMotion motion)> motions = new Dictionary<string, (long, VmdMotion)>();
        static readonly Dictionary<string, (long stamp, MmdSkeleton skeleton)> skeletons = new Dictionary<string, (long, MmdSkeleton)>();

        static readonly Dictionary<string, string> modelErrors = new Dictionary<string, string>();

        /// <summary>元モデルが読めず標準の骨格で代わりに再生しているときの原因。問題なければ null。</summary>
        public static string ModelError(MmdSettings s)
        {
            if (string.IsNullOrEmpty(s.sourceModel)) return null;
            Skeleton(s);
            return modelErrors.TryGetValue(s.sourceModel, out var e) ? e : null;
        }

        /// <summary>元モデルを読み直す(ファイルを直したあと)。</summary>
        public static void Retry(MmdSettings s)
        {
            skeletons.Remove(s.sourceModel);
            modelErrors.Remove(s.sourceModel);
        }

        public static long Stamp(string path)
        {
            if (string.IsNullOrEmpty(path)) return 0;
            var info = new FileInfo(path);
            return info.Exists ? info.LastWriteTimeUtc.Ticks ^ info.Length : -1;
        }

        public static VmdMotion Load(string path)
        {
            var stamp = Stamp(path);
            if (motions.TryGetValue(path, out var hit) && hit.stamp == stamp) return hit.motion;
            var motion = path.EndsWith(".vpd", StringComparison.OrdinalIgnoreCase) ? VpdReader.Read(path) : VmdReader.Read(path);
            motions[path] = (stamp, motion);
            return motion;
        }

        /// <summary>読めないファイルは null。描画中に例外で止めないための入口。</summary>
        public static VmdMotion TryLoad(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try { return Load(path); }
            catch (Exception e)
            {
                Debug.LogWarning("[Ymi Studio] " + e.Message);
                motions[path] = (Stamp(path), null);
                return null;
            }
        }

        public static MmdSkeleton Skeleton(MmdSettings s)
        {
            if (string.IsNullOrEmpty(s.sourceModel))
                return Mathf.Approximately(s.armAngle, 37f) ? MmdSkeleton.Standard : MmdSkeleton.Build(s.armAngle);
            var stamp = Stamp(s.sourceModel);
            if (skeletons.TryGetValue(s.sourceModel, out var hit) && hit.stamp == stamp) return hit.skeleton;
            MmdSkeleton skeleton;
            modelErrors.Remove(s.sourceModel);
            try { skeleton = MmdModel.Read(s.sourceModel).Skeleton(); }
            catch (Exception e)
            {
                Debug.LogWarning("[Ymi Studio] 元モデルを読めないため標準の骨格を使います: " + e.Message);
                modelErrors[s.sourceModel] = e.Message;
                skeleton = MmdSkeleton.Standard;
            }
            skeletons[s.sourceModel] = (stamp, skeleton);
            return skeleton;
        }

        public static void Clear() { motions.Clear(); skeletons.Clear(); modelErrors.Clear(); }
    }
}

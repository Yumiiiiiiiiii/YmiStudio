using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    // 値はすべてファイルのまま(MMD座標・MMD単位・30fps)で持つ。Unityへの変換は適用する側で行う。

    public struct BoneKey
    {
        public int frame;
        public Vector3 position;
        public Quaternion rotation;
        public byte[] curve;          // 64バイトの補間データ。null は直線
    }

    public struct MorphKey { public int frame; public float weight; }

    public struct CameraKey
    {
        public int frame;
        public float distance, fov;
        public Vector3 target, angles;  // angles はラジアン
        public byte[] curve;            // 24バイト
        public bool orthographic;
    }

    public struct LightKey { public int frame; public Color color; public Vector3 direction; }
    public struct ShadowKey { public int frame; public byte mode; public float distance; }
    public sealed class PropertyKey { public int frame; public bool visible = true; public Dictionary<string, bool> ik = new Dictionary<string, bool>(); }

    public sealed class VmdMotion
    {
        public const int Fps = 30;
        public string modelName = "";
        public readonly Dictionary<string, List<BoneKey>> bones = new Dictionary<string, List<BoneKey>>();
        public readonly Dictionary<string, List<MorphKey>> morphs = new Dictionary<string, List<MorphKey>>();
        public readonly List<CameraKey> cameras = new List<CameraKey>();
        public readonly List<LightKey> lights = new List<LightKey>();
        public readonly List<ShadowKey> shadows = new List<ShadowKey>();
        public readonly List<PropertyKey> properties = new List<PropertyKey>();
        public int lastFrame;

        public float Seconds => lastFrame / (float)Fps;
        public bool HasBones => bones.Count > 0;
        public bool HasMorphs => morphs.Count > 0;

        static readonly string[] Mouth = { "あ", "い", "う", "え", "お", "ん" };

        /// <summary>ファイル名ではなく中身で判定する: camera / motion / lip / face / light / empty</summary>
        public string Kind
        {
            get
            {
                if (cameras.Count > 0) return "camera";
                if (bones.Count > 0) return "motion";
                if (morphs.Count > 0) return morphs.Keys.All(Mouth.Contains) ? "lip" : "face";
                if (lights.Count > 0 || shadows.Count > 0) return "light";
                return "empty";
            }
        }
    }

    public static class MmdText
    {
        static Encoding sjis;
        public static Encoding ShiftJis => sjis ?? (sjis = Encoding.GetEncoding(932));

        /// <summary>固定長のShift-JIS。最初の0で切る。</summary>
        public static string Fixed(byte[] bytes)
        {
            var end = Array.IndexOf(bytes, (byte)0);
            return ShiftJis.GetString(bytes, 0, end < 0 ? bytes.Length : end);
        }

        /// <summary>VMD に書かれる名前(Shift-JIS で先頭15バイト)。長い名前のボーンはこれで照合する。</summary>
        public static string VmdName(string original) => Truncated(original, 15);

        public static string Truncated(string original, int size)
        {
            var bytes = ShiftJis.GetBytes(original ?? "");
            if (bytes.Length > size) Array.Resize(ref bytes, size);
            return Normalize(Fixed(bytes));
        }

        /// <summary>全角の英数字(ＩＫ、１など)と半角を同じ名前にそろえる。</summary>
        public static string Normalize(string name) => (name ?? "").Normalize(NormalizationForm.FormKC).Trim();
    }

    public static class VmdReader
    {
        public const long MaxBytes = 256L << 20;

        public static VmdMotion Read(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists) throw new FileNotFoundException("VMDファイルがありません: " + path);
            if (info.Length > MaxBytes) throw new InvalidDataException("VMDファイルが大きすぎます。");
            return Read(File.ReadAllBytes(path));
        }

        public static VmdMotion Read(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data, false)))
            {
                if (data.Length < 40) throw new InvalidDataException("VMDではありません(短すぎます)。");
                var header = MmdText.Fixed(r.ReadBytes(30));
                int nameLength;
                if (header.StartsWith("Vocaloid Motion Data 0002")) nameLength = 20;
                else if (header.StartsWith("Vocaloid Motion Data")) nameLength = 10;
                else throw new InvalidDataException("VMDではありません(ヘッダーが違います)。");
                var m = new VmdMotion { modelName = MmdText.Fixed(r.ReadBytes(nameLength)) };

                for (int i = 0, n = Count(r, 111, true); i < n; i++)
                {
                    var name = MmdText.Normalize(MmdText.Fixed(r.ReadBytes(15)));
                    var key = new BoneKey { frame = Frame(r, m), position = V3(r), rotation = Q(r), curve = r.ReadBytes(64) };
                    if (!m.bones.TryGetValue(name, out var list)) m.bones[name] = list = new List<BoneKey>();
                    list.Add(key);
                }
                for (int i = 0, n = Count(r, 23); i < n; i++)
                {
                    var name = MmdText.Normalize(MmdText.Fixed(r.ReadBytes(15)));
                    var key = new MorphKey { frame = Frame(r, m), weight = F(r) };
                    if (!m.morphs.TryGetValue(name, out var list)) m.morphs[name] = list = new List<MorphKey>();
                    list.Add(key);
                }
                for (int i = 0, n = Count(r, 61); i < n; i++)
                {
                    var c = new CameraKey { frame = Frame(r, m), distance = F(r), target = V3(r), angles = V3(r), curve = r.ReadBytes(24) };
                    c.fov = Mathf.Clamp(r.ReadUInt32(), 1, 170);
                    c.orthographic = r.ReadByte() != 0;
                    m.cameras.Add(c);
                }
                for (int i = 0, n = Count(r, 28); i < n; i++)
                {
                    var key = new LightKey { frame = Frame(r, m) };
                    var c = V3(r);
                    key.color = new Color(c.x, c.y, c.z);
                    key.direction = V3(r);
                    m.lights.Add(key);
                }
                for (int i = 0, n = Count(r, 9); i < n; i++)
                    m.shadows.Add(new ShadowKey { frame = Frame(r, m), mode = r.ReadByte(), distance = F(r) });
                for (int i = 0, n = Count(r, 9); i < n; i++)
                {
                    var p = new PropertyKey { frame = Frame(r, m), visible = r.ReadByte() != 0 };
                    var count = Count(r, 21);
                    for (int k = 0; k < count; k++)
                    {
                        var name = MmdText.Normalize(MmdText.Fixed(r.ReadBytes(20)));
                        p.ik[name] = r.ReadByte() != 0;
                    }
                    m.properties.Add(p);
                }

                // キーの並びは保証されないので時刻順にする
                // 同じフレームのキーは、ファイルで後にある方を残す
                foreach (var list in m.bones.Values) Order(list, k => k.frame);
                foreach (var list in m.morphs.Values) Order(list, k => k.frame);
                Order(m.cameras, k => k.frame);
                Order(m.lights, k => k.frame);
                Order(m.shadows, k => k.frame);
                Order(m.properties, k => k.frame);
                return m;
            }
        }

        static void Order<T>(List<T> keys, Func<T, int> frame)
        {
            var sorted = keys.OrderBy(frame).ToList();   // OrderBy は安定
            keys.Clear();
            foreach (var key in sorted)
                if (keys.Count > 0 && frame(keys[keys.Count - 1]) == frame(key)) keys[keys.Count - 1] = key;
                else keys.Add(key);
        }

        /// <summary>区間の件数。後ろの区間は省略されていてもよい。件数が残りのサイズを超えたら壊れている。</summary>
        static int Count(BinaryReader r, int record, bool required = false)
        {
            var left = r.BaseStream.Length - r.BaseStream.Position;
            if (left < 4)
            {
                if (required) throw new InvalidDataException("VMDが途中で切れています。");
                return 0;
            }
            var n = r.ReadUInt32();
            if ((long)n * record > left - 4) throw new InvalidDataException("VMDが壊れています(件数がファイルサイズを超えています)。");
            return (int)n;
        }

        static int Frame(BinaryReader r, VmdMotion m)
        {
            var f = r.ReadUInt32();
            if (f > 1000000) throw new InvalidDataException("VMDが壊れています(フレーム番号が異常です)。");
            m.lastFrame = Math.Max(m.lastFrame, (int)f);
            return (int)f;
        }

        static float F(BinaryReader r)
        {
            var v = r.ReadSingle();
            return float.IsNaN(v) || float.IsInfinity(v) ? 0 : v;
        }

        static Vector3 V3(BinaryReader r) => new Vector3(F(r), F(r), F(r));

        static Quaternion Q(BinaryReader r)
        {
            var q = new Quaternion(F(r), F(r), F(r), F(r));
            var length = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return length < 1e-4f ? Quaternion.identity : new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length);
        }
    }

    /// <summary>ポーズデータ(VPD)。1フレームだけのモーションとして扱う。</summary>
    public static class VpdReader
    {
        public static VmdMotion Read(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists) throw new FileNotFoundException("VPDファイルがありません: " + path);
            if (info.Length > 4 << 20) throw new InvalidDataException("VPDファイルが大きすぎます。");
            return Parse(File.ReadAllText(path, MmdText.ShiftJis));
        }

        public static VmdMotion Parse(string text)
        {
            if (!text.StartsWith("Vocaloid Pose Data file")) throw new InvalidDataException("VPDではありません。");
            text = Regex.Replace(text, "//[^\r\n]*", "");
            var m = new VmdMotion();
            foreach (Match block in Regex.Matches(text, @"(Bone|Morph)\d+\s*\{\s*([^\r\n]+?)\s*[\r\n]+([^}]*)\}"))
            {
                var name = MmdText.Normalize(block.Groups[2].Value);
                var values = block.Groups[3].Value.Split(new[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(v => float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : 0).ToArray();
                if (block.Groups[1].Value == "Morph")
                {
                    if (values.Length > 0) m.morphs[name] = new List<MorphKey> { new MorphKey { weight = values[0] } };
                }
                else if (values.Length >= 7)
                    m.bones[name] = new List<BoneKey> { new BoneKey
                    {
                        position = new Vector3(values[0], values[1], values[2]),
                        rotation = new Quaternion(values[3], values[4], values[5], values[6]).normalized,
                    } };
            }
            if (m.bones.Count == 0 && m.morphs.Count == 0) throw new InvalidDataException("VPDにポーズがありません。");
            return m;
        }
    }

    /// <summary>VMDの補間曲線と、任意の時刻(30fps基準の小数フレーム)の値。</summary>
    public static class MmdCurve
    {
        /// <summary>(0,0)-(x1,y1)-(x2,y2)-(1,1) のベジェで x に対する y を返す。</summary>
        public static float Bezier(float x1, float y1, float x2, float y2, float x)
        {
            if (Mathf.Approximately(x1, y1) && Mathf.Approximately(x2, y2)) return x;
            float lo = 0, hi = 1, t = x;
            for (int i = 0; i < 24; i++)
            {
                var u = 1 - t;
                var at = 3 * u * u * t * x1 + 3 * u * t * t * x2 + t * t * t;
                if (at > x) hi = t; else lo = t;
                t = (lo + hi) * 0.5f;
            }
            var v = 1 - t;
            return 3 * v * v * t * y1 + 3 * v * t * t * y2 + t * t * t;
        }

        /// <summary>frame 以下で最後のキー。すべてより前なら 0。</summary>
        public static int Index<T>(List<T> keys, float frame, Func<T, int> at)
        {
            int lo = 0, hi = keys.Count - 1;
            while (lo < hi)
            {
                var mid = (lo + hi + 1) / 2;
                if (at(keys[mid]) <= frame) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        public static (Vector3 position, Quaternion rotation) Bone(List<BoneKey> keys, float frame)
        {
            var i = Index(keys, frame, k => k.frame);
            var a = keys[i];
            if (i + 1 >= keys.Count || frame <= a.frame) return (a.position, a.rotation);
            var b = keys[i + 1];
            var x = (frame - a.frame) / (b.frame - a.frame);
            // 区間の曲線は後ろのキーが持つ。チャンネル c の x1,y1,x2,y2 は 16c, 16c+4, 16c+8, 16c+12
            float W(int c)
            {
                var d = b.curve;
                if (d == null) return x;
                // 行0の[2],[3]は物理フラグに使われるので、Zと回転のx1は各行の先頭から読む
                var o = c * 16;
                return Bezier(d[o] / 127f, d[o + 4] / 127f, d[o + 8] / 127f, d[o + 12] / 127f, x);
            }
            var p = new Vector3(Mathf.Lerp(a.position.x, b.position.x, W(0)), Mathf.Lerp(a.position.y, b.position.y, W(1)),
                Mathf.Lerp(a.position.z, b.position.z, W(2)));
            return (p, Quaternion.Slerp(a.rotation, b.rotation, W(3)));
        }

        public static float Morph(List<MorphKey> keys, float frame)
        {
            var i = Index(keys, frame, k => k.frame);
            var a = keys[i];
            if (i + 1 >= keys.Count || frame <= a.frame) return a.weight;
            var b = keys[i + 1];
            return Mathf.Lerp(a.weight, b.weight, (frame - a.frame) / (b.frame - a.frame));
        }

        public static CameraKey Camera(List<CameraKey> keys, float frame)
        {
            var i = Index(keys, frame, k => k.frame);
            var a = keys[i];
            if (i + 1 >= keys.Count || frame <= a.frame) return a;
            var b = keys[i + 1];
            // 隣り合うフレームのキーはカットの切り替え。高いfpsでも間を補間しない
            if (b.frame - a.frame <= 1) return a;
            var x = (frame - a.frame) / (b.frame - a.frame);
            // 並びは x1,x2,y1,y2。順は X, Y, Z, 回転, 距離, FOV
            float W(int c) => b.curve == null ? x
                : Bezier(b.curve[c * 4] / 127f, b.curve[c * 4 + 2] / 127f, b.curve[c * 4 + 1] / 127f, b.curve[c * 4 + 3] / 127f, x);
            return new CameraKey
            {
                frame = a.frame,
                target = new Vector3(Mathf.Lerp(a.target.x, b.target.x, W(0)), Mathf.Lerp(a.target.y, b.target.y, W(1)), Mathf.Lerp(a.target.z, b.target.z, W(2))),
                // 何回転もする指定があるので、角度はオイラーのまま補間する
                angles = Vector3.Lerp(a.angles, b.angles, W(3)),
                distance = Mathf.Lerp(a.distance, b.distance, W(4)),
                fov = Mathf.Lerp(a.fov, b.fov, W(5)),
                orthographic = a.orthographic,
            };
        }
    }
}

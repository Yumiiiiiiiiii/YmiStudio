using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>VMDの書き出し。自作のサンプルと試験データに使う。</summary>
    public static class VmdWriter
    {
        public static byte[] Write(VmdMotion m)
        {
            var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream))
            {
                void Name(string s, int size)
                {
                    var bytes = new byte[size];
                    var source = MmdText.ShiftJis.GetBytes(s ?? "");
                    Array.Copy(source, bytes, Math.Min(source.Length, size));
                    w.Write(bytes);
                }
                void V(Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
                Name("Vocaloid Motion Data 0002", 30);
                Name(m.cameras.Count > 0 ? "カメラ・照明" : m.modelName, 20);
                w.Write((uint)m.bones.Sum(b => b.Value.Count));
                foreach (var bone in m.bones)
                    foreach (var k in bone.Value)
                    {
                        Name(bone.Key, 15);
                        w.Write((uint)k.frame);
                        V(k.position);
                        w.Write(k.rotation.x); w.Write(k.rotation.y); w.Write(k.rotation.z); w.Write(k.rotation.w);
                        w.Write(k.curve ?? BoneCurve(20, 20, 107, 107));
                    }
                w.Write((uint)m.morphs.Sum(b => b.Value.Count));
                foreach (var morph in m.morphs)
                    foreach (var k in morph.Value) { Name(morph.Key, 15); w.Write((uint)k.frame); w.Write(k.weight); }
                w.Write((uint)m.cameras.Count);
                foreach (var c in m.cameras)
                {
                    w.Write((uint)c.frame); w.Write(c.distance); V(c.target); V(c.angles);
                    w.Write(c.curve ?? CameraCurve());
                    w.Write((uint)Mathf.RoundToInt(c.fov)); w.Write((byte)(c.orthographic ? 1 : 0));
                }
                w.Write(0u);   // light
                w.Write(0u);   // self shadow
                w.Write((uint)m.properties.Count);
                foreach (var p in m.properties)
                {
                    w.Write((uint)p.frame); w.Write((byte)(p.visible ? 1 : 0)); w.Write((uint)p.ik.Count);
                    foreach (var ik in p.ik) { Name(ik.Key, 20); w.Write((byte)(ik.Value ? 1 : 0)); }
                }
            }
            return stream.ToArray();
        }

        /// <summary>全チャンネル同じ曲線の補間データ。MMDと同じく1〜3行目は0行目を1バイトずつずらす。</summary>
        public static byte[] BoneCurve(byte x1, byte y1, byte x2, byte y2)
        {
            var row = new byte[16];
            for (int c = 0; c < 4; c++) { row[c] = x1; row[4 + c] = y1; row[8 + c] = x2; row[12 + c] = y2; }
            var data = new byte[64];
            for (int r = 0; r < 4; r++)
                for (int i = 0; i < 16; i++) data[r * 16 + i] = i + r < 16 ? row[i + r] : (byte)0;
            data[2] = 0; data[3] = 0;   // 物理フラグ(オン)
            return data;
        }

        public static byte[] CameraCurve() => Enumerable.Range(0, 24).Select(i => (byte)(i % 4 == 0 || i % 4 == 2 ? 20 : 107)).ToArray();
    }

    /// <summary>このパッケージ用に作った振り付けとカメラ。第三者の素材は含まない。</summary>
    public static class MmdSample
    {
        public static VmdMotion Motion()
        {
            var m = new VmdMotion { modelName = "YmiSample" };
            void Key(string bone, int frame, float x, float y, float z, float rx = 0, float ry = 0, float rz = 0)
            {
                if (!m.bones.TryGetValue(bone, out var list)) m.bones[bone] = list = new List<BoneKey>();
                list.Add(new BoneKey { frame = frame, position = new Vector3(x, y, z), rotation = Quaternion.Euler(rx, ry, rz) });
                m.lastFrame = Mathf.Max(m.lastFrame, frame);
            }
            void Morph(string name, int frame, float w)
            {
                if (!m.morphs.TryGetValue(name, out var list)) m.morphs[name] = list = new List<MorphKey>();
                list.Add(new MorphKey { frame = frame, weight = w });
            }
            // 8秒。30フレームごとに左右へ重心移動し、腕を振る
            for (int beat = 0; beat <= 8; beat++)
            {
                var f = beat * 30;
                var side = beat % 2 == 0 ? 1f : -1f;
                var edge = beat == 0 || beat == 8;
                Key("センター", f, edge ? 0 : side * 0.8f, edge ? 0 : -0.4f, 0);
                if (f < 240) Key("センター", f + 15, 0, -1.0f, 0);
                Key("下半身", f, 0, 0, 0, 0, edge ? 0 : side * 8, edge ? 0 : side * 6);
                Key("上半身", f, 0, 0, 0, 0, edge ? 0 : -side * 8, edge ? 0 : -side * 4);
                Key("頭", f, 0, 0, 0, 0, edge ? 0 : side * 10, edge ? 0 : side * 8);
                // 左腕は +Z回転で上がる(MMD座標、左は+X)
                Key("左腕", f, 0, 0, 0, 0, 0, edge ? 0 : beat % 2 == 0 ? 75 : 15);
                Key("右腕", f, 0, 0, 0, 0, 0, edge ? 0 : beat % 2 == 0 ? -15 : -75);
                Key("左ひじ", f, 0, 0, 0, 0, edge ? 0 : -50, edge ? 0 : 20);
                Key("右ひじ", f, 0, 0, 0, 0, edge ? 0 : 50, edge ? 0 : -20);
            }
            foreach (var (side, x, first) in new[] { ("左", 1f, 45), ("右", -1f, 105) })
            {
                Key(side + "足IK", 0, 0, 0, 0);
                for (int f = first; f + 30 <= 240; f += 120)
                {
                    Key(side + "足IK", f, 0, 0, 0);
                    Key(side + "足IK", f + 15, x * 1.2f, 1.6f, -0.6f);
                    Key(side + "足IK", f + 30, 0, 0, 0);
                }
                Key(side + "足IK", 240, 0, 0, 0);
            }
            for (int f = 0; f <= 180; f += 60)
            {
                Morph("まばたき", f, 0); Morph("まばたき", f + 4, 1); Morph("まばたき", f + 8, 0);
                Morph("あ", f + 20, 0); Morph("あ", f + 30, 0.7f); Morph("あ", f + 45, 0);
            }
            Morph("笑い", 0, 0); Morph("笑い", 150, 0); Morph("笑い", 165, 1); Morph("笑い", 210, 1); Morph("笑い", 225, 0);
            foreach (var list in m.bones.Values) list.Sort((a, b) => a.frame.CompareTo(b.frame));
            foreach (var list in m.morphs.Values) list.Sort((a, b) => a.frame.CompareTo(b.frame));
            return m;
        }

        public static VmdMotion Camera()
        {
            var m = new VmdMotion();
            void Key(int frame, float distance, float ty, float rx, float ry, float fov) =>
                m.cameras.Add(new CameraKey { frame = frame, distance = distance, target = new Vector3(0, ty, 0), angles = new Vector3(rx, ry, 0) * Mathf.Deg2Rad, fov = fov });
            Key(0, -45, 10.5f, 0, 0, 30);
            Key(119, -38, 11, -3, 18, 30);
            Key(120, -22, 15.5f, -2, -20, 30);   // カット
            Key(240, -40, 11, 0, 0, 30);
            m.lastFrame = 240;
            return m;
        }

        [MenuItem("Tools/Ymi Studio/MMDサンプルVMDを書き出す")]
        public static void Export()
        {
            var folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "YmiPhotoStudioData", "mmd", "sample");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "sample_motion.vmd"), VmdWriter.Write(Motion()));
            File.WriteAllBytes(Path.Combine(folder, "sample_camera.vmd"), VmdWriter.Write(Camera()));
            EditorUtility.RevealInFinder(Path.Combine(folder, "sample_motion.vmd"));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>キー列の評価と編集。時刻はフレーム(小数可)。</summary>
    public static class Curves
    {
        public static int IndexAt(List<Key> keys, double frame)
        {
            int i = -1;
            while (i + 1 < keys.Count && keys[i + 1].frame <= frame) i++;
            return i;
        }

        static float Slope(List<Key> keys, int i, int c, double fps)
        {
            var a = keys[Mathf.Max(0, i - 1)];
            var b = keys[Mathf.Min(keys.Count - 1, i + 1)];
            if (b.frame == a.frame) return 0;
            var k = keys[i];
            // 山と谷では傾きを0にして行き過ぎを防ぐ
            if (i > 0 && i < keys.Count - 1 && (k.v[c] - a.v[c]) * (b.v[c] - k.v[c]) <= 0) return 0;
            return (float)((b.v[c] - a.v[c]) / ((b.frame - a.frame) / fps));
        }

        public static float Ease(Interp interp, float t)
        {
            switch (interp)
            {
                case Interp.Constant: return 0;
                case Interp.EaseIn: return t * t;
                case Interp.EaseOut: return t * (2 - t);
                case Interp.EaseInOut: return t * t * (3 - 2 * t);
                default: return t;
            }
        }

        public static float Value(List<Key> keys, double frame, int c, double fps)
        {
            if (keys.Count == 0) return 0;
            var i = IndexAt(keys, frame);
            if (i < 0) return keys[0].v[c];
            if (i >= keys.Count - 1) return keys[keys.Count - 1].v[c];
            var a = keys[i]; var b = keys[i + 1];
            var span = b.frame - a.frame;
            var t = (float)((frame - a.frame) / span);
            if (a.interp != Interp.Smooth && a.interp != Interp.Bezier) return Mathf.LerpUnclamped(a.v[c], b.v[c], Ease(a.interp, t));
            var seconds = (float)(span / fps);
            var m0 = (a.interp == Interp.Bezier ? a.outTan : Slope(keys, i, c, fps)) * seconds;
            var m1 = (a.interp == Interp.Bezier ? b.inTan : Slope(keys, i + 1, c, fps)) * seconds;
            var t2 = t * t; var t3 = t2 * t;
            return (2 * t3 - 3 * t2 + 1) * a.v[c] + (t3 - 2 * t2 + t) * m0 + (-2 * t3 + 3 * t2) * b.v[c] + (t3 - t2) * m1;
        }

        public static string Text(List<Key> keys, double frame)
        {
            if (keys.Count == 0) return "";
            return keys[Mathf.Max(0, IndexAt(keys, frame))].s;
        }

        /// <summary>同じフレームのキーは置き換え、順序を保つ。</summary>
        public static Key Set(List<Key> keys, int frame, float[] v, string s = "", Interp interp = Interp.Smooth)
        {
            var i = keys.FindIndex(k => k.frame == frame);
            if (i >= 0) { keys[i].v = v; keys[i].s = s; return keys[i]; }
            var key = new Key { frame = frame, v = v, s = s, interp = interp };
            var at = keys.FindIndex(k => k.frame > frame);
            if (at < 0) keys.Add(key); else keys.Insert(at, key);
            return key;
        }

        /// <summary>重なりを残したまま時刻順に並べる(ドラッグの途中用)。</summary>
        public static void Order(List<Key> keys)
        {
            var sorted = keys.OrderBy(k => k.frame).ToList();
            keys.Clear(); keys.AddRange(sorted);
        }

        /// <summary>keep と同じフレームにある他のキーを消し、時刻順に並べる。</summary>
        public static void Settle(List<Key> keys, ICollection<Key> keep)
        {
            var frames = new HashSet<int>(keys.Where(keep.Contains).Select(k => k.frame));
            keys.RemoveAll(k => !keep.Contains(k) && frames.Contains(k.frame));
            Sort(keys);
        }

        public static void Sort(List<Key> keys)
        {
            // 同じフレームに重なったら後から来た方を残す
            var map = new SortedDictionary<int, Key>();
            foreach (var k in keys) map[k.frame] = k;
            keys.Clear(); keys.AddRange(map.Values);
        }

        /// <summary>角度を直前の値に近い回り方へ直す。意図した多回転は値を直接入れる。</summary>
        public static float Unwrap(float previous, float angle) => previous + Mathf.DeltaAngle(previous, angle);

        /// <summary>選んだキーを時間方向に反転する。</summary>
        public static void Reverse(List<Key> keys, int from, int to)
        {
            foreach (var k in keys.Where(k => k.frame >= from && k.frame <= to))
            {
                k.frame = from + to - k.frame;
                var t = k.inTan; k.inTan = -k.outTan; k.outTan = -t;
            }
            Sort(keys);
        }

        /// <summary>許容誤差内で再現できるキーを間引く(Ramer-Douglas-Peucker)。線形補間になる。</summary>
        public static List<Key> Reduce(List<Key> keys, float tolerance)
        {
            if (keys.Count < 3 || keys[0].v == null) return keys;
            var keep = new bool[keys.Count];
            keep[0] = keep[keys.Count - 1] = true;
            var stack = new Stack<(int, int)>();
            stack.Push((0, keys.Count - 1));
            while (stack.Count > 0)
            {
                var (a, b) = stack.Pop();
                float worst = 0; int at = -1;
                for (int i = a + 1; i < b; i++)
                {
                    var t = (keys[i].frame - keys[a].frame) / (float)(keys[b].frame - keys[a].frame);
                    float d = 0;
                    for (int c = 0; c < keys[i].v.Length; c++) d = Mathf.Max(d, Mathf.Abs(keys[i].v[c] - Mathf.Lerp(keys[a].v[c], keys[b].v[c], t)));
                    if (d > worst) { worst = d; at = i; }
                }
                if (worst > tolerance) { keep[at] = true; stack.Push((a, at)); stack.Push((at, b)); }
            }
            var result = keys.Where((k, i) => keep[i]).ToList();
            foreach (var k in result) k.interp = Interp.Linear;
            return result;
        }
    }
}

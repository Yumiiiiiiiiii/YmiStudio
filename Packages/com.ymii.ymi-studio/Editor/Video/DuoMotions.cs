using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>2人の動き。2人用ポーズを時刻で切り替え、接触と往復運動を足す。</summary>
    public sealed class DuoMotion
    {
        public string id, name;
        public float length = 4;
        public (float t, string pose)[] steps;    // pose が "solo" ならそのまま立つ
        public string motionA, motionB;           // ポーズの後に重ねる単独モーション
        public float walk;                        // 2人で前に進む距離(身長比)
    }

    public static class DuoMotions
    {
        static DuoMotion D(string id, string name, float length, string steps, string motionA = null, string motionB = null, float walk = 0) =>
            new DuoMotion
            {
                id = id, name = name, length = length, motionA = motionA, motionB = motionB, walk = walk,
                steps = steps.Split(' ').Select(s => s.Split(':')).Select(s => (float.Parse(s[0], System.Globalization.CultureInfo.InvariantCulture), s[1])).ToArray(),
            };

        public static readonly List<DuoMotion> All = new List<DuoMotion>
        {
            D("pair_line", "並んで立つ", 4, "0:side_peace"),
            D("pair_wave", "2人で手を振る", 4, "0:wave_together"),
            D("pair_high_five", "ハイタッチ", 4, "0:side_peace 0.8:high_five 2.6:side_peace"),
            D("pair_fist", "グータッチ", 4, "0:side_peace 0.8:fist_bump 2.6:side_peace"),
            D("pair_heart", "2人でハートを作る", 4, "0:side_peace 1:big_heart"),
            D("pair_half_heart", "片手ずつハート", 4, "0:side_peace 1:half_heart"),
            D("pair_hold", "手をつなぐ", 4, "0:side_peace 1:hold_hands"),
            D("pair_walk", "手をつないで歩く", 5, "0:walk_side", null, null, 0.9f),
            D("pair_lead", "手を引く", 5, "0:lead_hand", null, null, 0.9f),
            D("pair_shoulder", "肩を組む", 4, "0:side_peace 0.9:shoulder_wrap"),
            D("pair_pat", "頭を撫でる", 5, "0:side_peace 1:head_pat"),
            D("pair_poke", "頬をつつく", 4, "0:side_peace 1:poke_cheek"),
            D("pair_hug", "ハグ", 5, "0:gaze_hands 1.5:hug_front"),
            D("pair_back_hug", "後ろからハグ", 5, "0:side_peace 1.5:hug_back"),
            D("pair_gaze", "お互いを見る", 4, "0:side_peace 1:gaze_hands"),
            D("pair_cheek", "顔を寄せる", 4, "0:side_peace 1:cheek_to_cheek"),
            D("pair_jump", "同時にジャンプ", 3, "0:side_peace 0.6:jump_together 2.2:side_peace"),
            D("pair_sit", "一緒に座る", 5, "0:side_peace 1.6:bench_two"),
            D("pair_bouquet", "花束を渡す", 5, "0:side_peace 1.2:give_bouquet"),
            D("pair_gift", "プレゼントを渡す", 5, "0:side_peace 1.2:give_gift"),
            D("pair_selfie", "自撮り", 4, "0:side_peace 0.9:selfie_two"),
            D("pair_look_back", "一緒に振り返る", 4, "0:back_to_back 1.8:side_peace"),
            D("pair_peace", "2人でピース", 4, "0:double_peace"),
        };

        public static DuoMotion Get(string id) => All.FirstOrDefault(d => d.id == id) ?? All[0];

        public static void Add(VideoProject p, DuoMotion motion, int start, float[] heights, float[] legs)
        {
            if (p.baseState.actors.Count < 2) return;
            var end = start + p.Frame(motion.length);
            p.clips.RemoveAll(c => c.actor < 2 && c.start >= start && c.start < end);
            p.contacts.RemoveAll(c => c.start >= start && c.start < end);
            for (int i = 0; i < motion.steps.Length; i++)
            {
                var (t, pose) = motion.steps[i];
                var from = start + p.Frame(t);
                var to = i + 1 < motion.steps.Length ? start + p.Frame(motion.steps[i + 1].t) : end;
                var def = PoseLibrary.Duos.FirstOrDefault(d => d.id == pose);
                if (def == null) continue;
                var temp = p.baseState.Clone();
                DuoApply.Apply(temp, def, false, false, heights, legs);
                for (int a = 0; a < 2; a++)
                {
                    var actor = temp.actors[a];
                    var blend = p.Frame(i == 0 ? 0.4 : 0.6);
                    p.clips.Add(new Clip { actor = a, kind = "pose", id = actor.poseId, start = from, length = Mathf.Max(1, to - from), blend = blend });
                    var target = "actor" + a;
                    var position = actor.position;
                    var move = motion.walk * (heights[0] + heights[1]) * 0.5f;
                    Curves.Set(p.Get(target, "position").keys, from + blend, V(position), "", move > 0 ? Interp.Linear : Interp.Smooth);
                    Curves.Set(p.Get(target, "position").keys, Mathf.Max(from + blend + 1, to - 1), V(position + Vector3.forward * move), "", Interp.Smooth);
                    var yaw = p.Get(target, "yaw").keys;
                    var value = yaw.Count > 0 ? Curves.Unwrap(yaw[yaw.Count - 1].v[0], actor.yaw) : actor.yaw;
                    Curves.Set(yaw, from + blend, new[] { value });
                    Curves.Set(yaw, Mathf.Max(from + blend + 1, to - 1), new[] { value });
                    Curves.Set(p.Get(target, "crouch").keys, from + blend, new[] { actor.crouch });
                    Curves.Set(p.Get(target, "gaze").keys, from, null, actor.gaze.ToString(), Interp.Constant);
                    Curves.Set(p.Get(target, "expression").keys, from, null, actor.expressionId, Interp.Constant);
                }
                foreach (var contact in temp.contacts)
                    p.contacts.Add(new ContactSpan { contact = contact, start = from + p.Frame(0.25), end = to, fade = p.Frame(0.35) });
            }
        }

        static float[] V(Vector3 v) => new[] { v.x, v.y, v.z };
    }
}

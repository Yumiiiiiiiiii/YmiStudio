using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>
    /// 内蔵モーション。撮影用ポーズの間を時刻で補間し、手振りなどの往復運動と移動を足す。
    /// すべて時刻だけで決まるので、何度描いても同じになる。
    /// </summary>
    public sealed class MotionDef
    {
        public string id, name, category;
        public float length = 3f;
        public string expression = "smile", parts = "all";
        public readonly List<(float t, string pose)> keys = new List<(float, string)>();
        public readonly List<Osc> waves = new List<Osc>();
        public Func<float, Vector3> move;      // x=横, y=上, z=前(脚長単位)
        public Func<float, float> turn;        // 度
        public Func<float, PoseDef> gait;      // 歩き・走りはここで姿勢を作る
        public bool periodic;                  // 長さを超えても同じ周期で続く
    }

    public struct Osc
    {
        public HumanBodyBones bone;
        public Vector3 axis;                   // 体の向き基準
        public float degrees, hz, from, to, phase;
    }

    public static partial class MotionLibrary
    {
        public static readonly string[] Categories = { "日常", "かわいい", "動作", "アバター紹介" };

        static MotionDef M(string category, string id, string name, float length, string expression, string keys)
        {
            var m = new MotionDef { id = id, name = name, category = category, length = length, expression = expression };
            foreach (var pair in keys.Split(' '))
            {
                var p = pair.Split(':');
                m.keys.Add((float.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), p[1]));
            }
            return m;
        }

        static MotionDef Wave(this MotionDef m, HumanBodyBones bone, Vector3 axis, float degrees, float hz, float from = 0, float to = 999, float phase = 0)
        { m.waves.Add(new Osc { bone = bone, axis = axis, degrees = degrees, hz = hz, from = from, to = to, phase = phase }); return m; }
        static MotionDef Move(this MotionDef m, Func<float, Vector3> f) { m.move = f; return m; }
        static MotionDef Turn(this MotionDef m, Func<float, float> f) { m.turn = f; return m; }
        static MotionDef Parts(this MotionDef m, string parts) { m.parts = parts; return m; }
        static float S(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));

        static MotionDef Gait(string id, string name, float cycle, float stride, float lift, float arm, float lean, float speed, float hop, string expression)
        {
            var m = new MotionDef { id = id, name = name, category = "動作", length = cycle * 4, expression = expression, periodic = true };
            var still = PoseLibrary.Get("natural_stand");
            m.gait = t =>
            {
                var w = t / cycle * Mathf.PI * 2;
                var s = Mathf.Sin(w);
                var c = Mathf.Cos(w);
                return new PoseDef
                {
                    id = id, keepFeet = true, spine = new Vector3(lean, -s * 3, 0), chest = new Vector3(lean * 0.5f, -s * 5, 0), head = new Vector3(-lean, s * 3, 0),
                    hipsOffset = new Vector3(0, -0.035f + Mathf.Abs(c) * 0.025f + hop * Mathf.Abs(s), 0),
                    legL = new LegSpec(0, lift * Mathf.Max(0, c) + hop * Mathf.Abs(s), stride * s).Turn(4, lift * 80 * Mathf.Max(0, c)),
                    legR = new LegSpec(0, lift * Mathf.Max(0, -c) + hop * Mathf.Abs(s), -stride * s).Turn(4, lift * 80 * Mathf.Max(0, -c)),
                    left = new ArmSpec(Anchor.Shoulder, new Vector3(0.14f, -0.93f, -arm * s), still.left.elbow, new Vector3(0.05f, -1, -arm * s), still.left.palm, "relaxed"),
                    right = new ArmSpec(Anchor.Shoulder, new Vector3(0.14f, -0.93f, arm * s), still.right.elbow, new Vector3(0.05f, -1, arm * s), still.right.palm, "relaxed"),
                };
            };
            if (speed > 0) m.move = t => new Vector3(0, 0, speed * t);
            return m;
        }

        static List<MotionDef> Build()
        {
            const HumanBodyBones head = HumanBodyBones.Head, neck = HumanBodyBones.Neck, chest = HumanBodyBones.Chest, spine = HumanBodyBones.Spine,
                handR = HumanBodyBones.RightHand, handL = HumanBodyBones.LeftHand, lowR = HumanBodyBones.RightLowerArm, lowL = HumanBodyBones.LeftLowerArm;
            var z = Vector3.forward; var y = Vector3.up; var x = Vector3.right;
            var list = new List<MotionDef>
            {
                // ---- 日常 ----
                M("日常", "idle", "自然な待機", 6, "smile", "0:natural_stand 2:contrapposto 4:natural_stand 6:natural_stand"),
                M("日常", "breathe", "呼吸", 4, "gentle", "0:natural_stand 4:natural_stand").Wave(chest, x, 2.2f, 0.25f),
                M("日常", "blink_smile", "まばたきと微笑み", 3, "gentle", "0:hands_front 3:hands_front"),
                M("日常", "tilt", "首をかしげる", 3, "gentle", "0:natural_stand 0.8:head_tilt 2.2:head_tilt 3:natural_stand"),
                M("日常", "look_back", "振り返る", 4, "gentle", "0:look_back 1.2:look_back 2.6:natural_stand 4:natural_stand"),
                M("日常", "hair_touch", "髪を触る", 4, "gentle", "0:natural_stand 0.9:hair_touch 3:hair_touch 4:natural_stand").Wave(handR, z, 8, 0.8f, 1, 3),
                M("日常", "hair_ear", "髪を耳にかける", 4, "serene", "0:natural_stand 1.2:hair_ear 2.8:hair_ear 4:natural_stand"),
                M("日常", "stretch", "背伸び", 5, "relieved", "0:natural_stand 1.5:stretch 3.5:stretch 5:natural_stand"),
                M("日常", "yawn", "あくび", 4, "yawn", "0:natural_stand 1:sleeve_mouth 3:sleeve_mouth 4:natural_stand").Wave(head, x, 5, 0.25f, 0.8f, 3.2f),
                M("日常", "look_around", "辺りを見回す", 6, "normal", "0:natural_stand 6:natural_stand").Wave(head, y, 35, 0.33f).Wave(neck, y, 12, 0.33f),
                // ---- かわいい ----
                M("かわいい", "wave_hand", "手を振る", 4, "big_smile", "0:natural_stand 0.7:wave 3.3:wave 4:natural_stand").Wave(lowR, z, 18, 1.6f, 0.7f, 3.3f),
                M("かわいい", "wave_both", "両手で手を振る", 4, "big_smile", "0:natural_stand 0.7:double_peace 3.3:double_peace 4:natural_stand")
                    .Wave(lowR, z, 16, 1.6f, 0.7f, 3.3f).Wave(lowL, z, 16, 1.6f, 0.7f, 3.3f),
                M("かわいい", "peace", "ピース", 3, "big_smile", "0:natural_stand 0.6:face_peace 2.4:face_peace 3:natural_stand"),
                M("かわいい", "double_peace", "ダブルピース", 3, "big_smile", "0:natural_stand 0.7:double_peace 2.4:double_peace 3:natural_stand").Wave(spine, z, 4, 1, 0.8f, 2.4f),
                M("かわいい", "finger_heart", "指ハート", 3, "wink_l", "0:natural_stand 0.8:finger_heart 2.4:finger_heart 3:natural_stand"),
                M("かわいい", "heart", "両手ハート", 3.5f, "shy_smile", "0:natural_stand 1:double_heart 2.8:double_heart 3.5:natural_stand"),
                M("かわいい", "wink", "ウインク", 2.5f, "wink_r", "0:face_peace 2.5:face_peace").Wave(head, z, 5, 0.4f),
                M("かわいい", "cat", "猫の手", 3.5f, "cat", "0:natural_stand 0.6:cat_paws 3:cat_paws 3.5:natural_stand").Wave(handR, x, 20, 1.5f, 0.7f, 3).Wave(handL, x, 20, 1.5f, 0.7f, 3, Mathf.PI),
                M("かわいい", "shy", "照れる", 4, "embarrassed", "0:natural_stand 1:shy_hide 3:shy_hide 4:natural_stand").Wave(spine, y, 5, 0.6f, 1, 3),
                M("かわいい", "cheek", "頬に手を添える", 3.5f, "gentle", "0:natural_stand 1:cheek_one 2.7:cheek_one 3.5:natural_stand"),
                // ---- 動作 ----
                Gait("walk", "歩く", 1.1f, 0.22f, 0.09f, 0.22f, 2, 0.75f, 0, "smile"),
                Gait("run", "走る", 0.7f, 0.34f, 0.24f, 0.55f, 12, 2.2f, 0, "big_smile"),
                Gait("skip", "スキップ", 0.9f, 0.24f, 0.2f, 0.45f, 3, 1.1f, 0.05f, "big_smile"),
                M("動作", "jump", "ジャンプ", 2.2f, "big_smile", "0:natural_stand 0.45:natural_stand 0.8:jump 1.3:jump 1.7:natural_stand 2.2:natural_stand")
                    .Move(t => new Vector3(0, t > 0.2f && t < 0.55f ? -0.07f * Mathf.Sin(Mathf.InverseLerp(0.2f, 0.55f, t) * Mathf.PI)
                        : 0.28f * Mathf.Sin(Mathf.InverseLerp(0.55f, 1.55f, t) * Mathf.PI), 0)),
                M("動作", "spin_turn", "ターン", 2, "big_smile", "0:natural_stand 0.4:turn 1.6:turn 2:natural_stand").Turn(t => 360 * S(0.2f, 1.8f, t)),
                M("動作", "sit_down", "座る", 2.5f, "smile", "0:natural_stand 0.3:natural_stand 1.8:chair_sit 2.5:chair_sit"),
                M("動作", "stand_up", "立ち上がる", 2.5f, "smile", "0:chair_sit 0.5:chair_sit 2:natural_stand 2.5:natural_stand"),
                M("動作", "crouch", "しゃがむ", 3, "smile", "0:natural_stand 1.2:knees_hug 3:knees_hug"),
                M("動作", "reach", "手を伸ばす", 3, "gentle", "0:natural_stand 1:reach 2.2:reach 3:natural_stand"),
                M("動作", "pick_up", "物を拾う", 3.5f, "normal", "0:natural_stand 1.3:lean_peek 2:lean_peek 3.5:natural_stand")
                    .Move(t => new Vector3(0, -0.22f * S(0.2f, 1.3f, t) * (1 - S(2, 3.2f, t)), 0)).Wave(spine, x, 14, 0.2857f, 0.2f, 3.2f),
                // ---- アバター紹介 ----
                M("アバター紹介", "intro_turn", "正面から振り返る", 4, "smile", "0:natural_stand 1.4:look_back 2.6:look_back 4:natural_stand"),
                M("アバター紹介", "slow_spin", "ゆっくり一回転", 8, "gentle", "0:natural_stand 8:natural_stand").Turn(t => 360 * S(0.3f, 7.7f, t)),
                M("アバター紹介", "show_outfit", "衣装を見せる", 5, "big_smile", "0:natural_stand 1:float 2.5:float 4:natural_stand 5:natural_stand")
                    .Move(t => Vector3.zero).Turn(t => 25 * Mathf.Sin(t * 1.6f) * S(0.5f, 1.2f, t) * (1 - S(3.8f, 4.6f, t))),
                M("アバター紹介", "show_sleeve", "袖を見せる", 4, "smile", "0:natural_stand 1:sleeve_mouth 3:sleeve_mouth 4:natural_stand").Wave(lowR, y, 12, 0.7f, 1, 3),
                M("アバター紹介", "point_accessory", "アクセサリーを指差す", 4, "wink_r", "0:natural_stand 1:shush 3:shush 4:natural_stand"),
                M("アバター紹介", "swing_hair", "髪の毛を揺らす", 4, "big_smile", "0:natural_stand 1:hair_flip 3:hair_flip 4:natural_stand").Wave(head, y, 28, 1f, 0.5f, 2.5f),
                M("アバター紹介", "approach", "カメラへ近づく", 3.5f, "smile", "0:walk 2.6:walk 3.5:natural_stand").Move(t => new Vector3(0, 0, 0.9f * S(0, 3, t))),
                M("アバター紹介", "leave", "カメラから離れる", 3.5f, "gentle", "0:natural_stand 0.6:walk 3.5:walk").Move(t => new Vector3(0, 0, -0.9f * S(0.3f, 3.4f, t))),
                M("アバター紹介", "bow", "お辞儀", 3.5f, "closed_smile", "0:hands_front 3.5:hands_front").Wave(spine, x, 36, 0.3333f, 0.5f, 2),
                M("アバター紹介", "bye", "最後に手を振る", 4, "closed_smile", "0:natural_stand 0.8:wave 4:wave").Wave(lowR, z, 18, 1.4f, 0.8f, 4).Wave(head, z, 6, 0.5f, 0.8f, 4),
                M("アバター紹介", "greeting", "ごあいさつ(8秒)", 8, "smile",
                    "0:natural_stand 1:point_camera 2:natural_stand 3:wave 4:face_peace 5:face_peace 6:wave 8:natural_stand").Wave(lowR, z, 16, 1.5f, 6, 7.4f),
            };
            return list;
        }

        static List<MotionDef> all;
        public static List<MotionDef> All => all ?? (all = Build());
        public static MotionDef Get(string id) => All.FirstOrDefault(m => m.id == id) ?? All[0];

        /// <summary>時刻 t(秒)の姿勢を rig に作る。</summary>
        public static void Apply(AvatarRig rig, ActorState actor, string id, float t, bool loop)
        {
            var m = Get(id);
            var local = m.periodic ? t : loop ? Mathf.Repeat(t, m.length) : Mathf.Min(t, m.length);
            var mirror = actor.mirror;
            if (m.gait != null)
            {
                actor.poseId = "natural_stand";
                PoseSolver.Apply(rig, actor, m.gait(local));
            }
            else
            {
                var i = 0;
                while (i + 1 < m.keys.Count && m.keys[i + 1].t <= local) i++;
                var a = m.keys[i];
                var b = m.keys[Mathf.Min(i + 1, m.keys.Count - 1)];
                var w = b.t > a.t ? Mathf.SmoothStep(0, 1, (local - a.t) / (b.t - a.t)) : 0;
                Solve(rig, actor, a.pose);
                if (b.pose != a.pose && w > 0)
                {
                    var from = BoneSnapshot.Take(rig);
                    Solve(rig, actor, b.pose);
                    var to = BoneSnapshot.Take(rig);
                    BoneSnapshot.Blend(rig, from, to, w, true);
                }
            }

            var root = rig.Root.transform;
            foreach (var o in m.waves)
            {
                if (local < o.from || local > o.to) continue;
                var bone = rig.Bone(o.bone) ?? rig.Bone(HumanBodyBones.Spine);
                // 区間の端は少しずつ効かせる
                var envelope = Mathf.Clamp01(Mathf.Min((local - o.from) / 0.25f, (Mathf.Min(o.to, m.length) - local) / 0.25f));
                var degrees = o.degrees * envelope * Mathf.Sin((local - o.from) * o.hz * Mathf.PI * 2 + o.phase);
                // お辞儀のような片側だけの動きは、戻り側を使わない
                if (o.degrees > 30 && o.axis == Vector3.right) degrees = Mathf.Max(0, degrees);
                var axis = mirror ? Vector3.Scale(o.axis, new Vector3(1, -1, -1)) : o.axis;
                bone.rotation = Quaternion.AngleAxis(degrees, root.rotation * axis) * bone.rotation;
            }

            if (m.move != null)
            {
                var d = m.move(local);
                if (mirror) d.x = -d.x;
                root.position += root.rotation * (d * rig.LegLength * root.localScale.x);
            }
            if (m.turn != null)
            {
                var yaw = m.turn(local) * (mirror ? -1 : 1);
                root.rotation = root.rotation * Quaternion.Euler(0, yaw, 0);
            }
        }

        static void Solve(AvatarRig rig, ActorState actor, string pose)
        {
            actor.poseId = pose;
            PoseSolver.Apply(rig, actor, PoseLibrary.Get(pose));
        }
    }
}

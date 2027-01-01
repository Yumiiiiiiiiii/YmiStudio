using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>被写体の大きさ。カメラの距離と高さはここから決める。</summary>
    public struct Subject
    {
        public Vector3 center;     // 足元の中心
        public float height;       // 一番高いアバターの身長(m)
        public float width;        // 2人の横の広がり(m)
        public float facing;       // 正面の向き(度)
    }

    public struct Shot
    {
        public float yaw, pitch, distance, height, focal, roll;  // distance/height は身長比
    }

    public sealed class CameraMove
    {
        public string id, name;
        public float length = 4;
        public Shot from, to;
        public bool linear;
        public float shake;
        public float arc;           // 途中の高さの盛り上がり(身長比)
    }

    public sealed class Template
    {
        public string id, name, description;
        public float seconds = 15;
        public bool pair, loop, vertical;
        public string motions = "";          // "id@開始秒" の列。pair のときは 2人の動きID
        public string cameras = "";          // "id@開始秒:秒数"
        public string lighting = "soft_studio", background = "studio_white", filter = "natural", expression = "smile";
        public string effects = "";          // "id=強さ"
        public float wind;
    }

    public static class Content
    {
        static Shot S(float yaw, float pitch, float distance, float height, float focal = 70, float roll = 0) =>
            new Shot { yaw = yaw, pitch = pitch, distance = distance, height = height, focal = focal, roll = roll };

        static CameraMove M(string id, string name, float length, Shot from, Shot to, float shake = 0, float arc = 0, bool linear = false) =>
            new CameraMove { id = id, name = name, length = length, from = from, to = to, shake = shake, arc = arc, linear = linear };

        public static readonly List<CameraMove> Moves = new List<CameraMove>
        {
            M("gentle_push", "そっと寄る", 12, S(0, 2, 1.38f, 0.73f), S(0, 2, 1.18f, 0.76f)),
            M("zoom_in", "ゆっくりズームイン", 5, S(0, 3, 3.4f, 0.55f), S(0, 3, 2.1f, 0.68f)),
            M("zoom_out", "ゆっくりズームアウト", 5, S(0, 3, 1.5f, 0.82f), S(0, 3, 3.6f, 0.54f)),
            M("feet_to_face", "足元から顔へ", 5, S(0, 4, 1.5f, 0.12f), S(0, 0, 1.3f, 0.86f)),
            M("face_to_full", "顔から全身へ", 5, S(8, 0, 0.9f, 0.88f, 85), S(0, 4, 3.5f, 0.52f)),
            M("slide_lr", "左から右へスライド", 5, S(-28, 3, 3, 0.55f), S(28, 3, 3, 0.55f)),
            M("slide_rl", "右から左へスライド", 5, S(28, 3, 3, 0.55f), S(-28, 3, 3, 0.55f)),
            M("half_orbit", "180度回転", 6, S(-90, 5, 3.2f, 0.55f), S(90, 5, 3.2f, 0.55f)),
            M("full_orbit", "360度回転", 10, S(0, 6, 3.3f, 0.55f), S(360, 6, 3.3f, 0.55f), 0, 0, true),
            M("spiral", "螺旋移動", 8, S(-160, -4, 2.6f, 0.2f), S(160, 14, 3.2f, 0.85f)),
            M("back_to_front", "背中から正面へ", 6, S(180, 5, 3, 0.55f), S(0, 3, 2.7f, 0.6f)),
            M("follow_back", "振り返り追従", 4, S(30, 3, 2.4f, 0.68f), S(-10, 0, 1.8f, 0.78f)),
            M("eyes", "目元アップ", 3, S(14, 0, 0.62f, 0.89f, 105), S(4, 0, 0.55f, 0.89f, 110)),
            M("outfit", "衣装紹介", 7, S(-20, 8, 1.8f, 0.68f), S(20, 0, 1.9f, 0.3f)),
            M("hair", "髪型紹介", 7, S(-120, 8, 1.5f, 0.85f, 80), S(40, 4, 1.4f, 0.85f, 80)),
            M("accessory", "アクセサリー紹介", 4, S(30, 6, 0.95f, 0.8f, 100), S(-15, 2, 0.9f, 0.78f, 100)),
            M("between", "2人の間を移動", 5, S(-35, 2, 2.2f, 0.72f), S(35, 2, 2.2f, 0.72f), 0, 0.04f),
            M("pair_orbit", "2人を中心に回転", 8, S(-60, 6, 3.8f, 0.55f), S(60, 6, 3.8f, 0.55f)),
            M("cinema", "映画風", 7, S(-18, -3, 2.3f, 0.62f, 100, -2), S(-6, -1, 2.0f, 0.72f, 100, 0)),
            M("phone", "スマホ撮影風", 5, S(6, 2, 2.4f, 0.62f, 35, 1.5f), S(-4, 4, 2.2f, 0.68f, 35, -1.5f), 0.45f),
            M("selfie", "自撮り風", 5, S(16, 14, 0.85f, 0.93f, 28, 6), S(8, 10, 0.8f, 0.92f, 28, 3), 0.3f),
            M("front_full", "正面の全身(固定)", 4, S(0, 3, 3.4f, 0.54f), S(0, 3, 3.4f, 0.54f)),
            M("front_bust", "正面のバスト(固定)", 4, S(0, 0, 1.45f, 0.8f, 85), S(0, 0, 1.45f, 0.8f, 85)),
            M("dolly_zoom", "ドリーズーム", 5, S(0, 2, 1.6f, 0.75f, 35), S(0, 2, 5.5f, 0.75f, 120)),
        };

        public static CameraMove Move(string id) => Moves.FirstOrDefault(m => m.id == id) ?? Moves[0];

        public static (Vector3 position, Vector3 euler) Place(Shot shot, Subject s)
        {
            var width = Mathf.Max(0, s.width - 0.3f);
            var target = s.center + Vector3.up * (shot.height * s.height);
            var rotation = Quaternion.Euler(shot.pitch, s.facing + 180 + shot.yaw, shot.roll);
            var distance = shot.distance * s.height + width * shot.focal / 45f;
            return (target - rotation * Vector3.forward * distance, rotation.eulerAngles);
        }

        /// <summary>カメラワークをキーにして書き込む。同じ区間の既存キーは置き換える。</summary>
        public static void AddMove(VideoProject p, int camera, CameraMove move, int start, int length, Subject subject)
        {
            var target = "camera" + camera;
            var end = start + Mathf.Max(1, length);
            foreach (var t in p.tracks.Where(t => t.target == target)) t.keys.RemoveAll(k => k.frame >= start && k.frame <= end);
            // 回り込みは中間のキーがないと直線で横切るので、細かく打つ
            var steps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(move.to.yaw - move.from.yaw) / 20f), 4, 24);
            var previous = new float?[3];
            for (int i = 0; i <= steps; i++)
            {
                var u = i / (float)steps;
                var e = move.linear ? u : Mathf.SmoothStep(0, 1, u);
                var shot = new Shot
                {
                    yaw = Mathf.LerpUnclamped(move.from.yaw, move.to.yaw, e), pitch = Mathf.Lerp(move.from.pitch, move.to.pitch, e),
                    distance = Mathf.Lerp(move.from.distance, move.to.distance, e), height = Mathf.Lerp(move.from.height, move.to.height, e) + move.arc * Mathf.Sin(u * Mathf.PI),
                    focal = Mathf.Lerp(move.from.focal, move.to.focal, e), roll = Mathf.Lerp(move.from.roll, move.to.roll, e),
                };
                var (position, euler) = Place(shot, subject);
                var frame = start + Mathf.RoundToInt(u * (end - start));
                var interp = Interp.Smooth;
                Curves.Set(p.Get(target, "position").keys, frame, new[] { position.x, position.y, position.z }, "", interp);
                var angles = new[] { euler.x, euler.y, euler.z };
                var names = new[] { "pitch", "yaw", "roll" };
                for (int a = 0; a < 3; a++)
                {
                    var value = previous[a].HasValue ? Curves.Unwrap(previous[a].Value, angles[a]) : Mathf.DeltaAngle(0, angles[a]);
                    previous[a] = value;
                    Curves.Set(p.Get(target, names[a]).keys, frame, new[] { value }, "", interp);
                }
                Curves.Set(p.Get(target, "focal").keys, frame, new[] { shot.focal }, "", interp);
            }
            if (move.shake > 0)
            {
                var shake = p.Get("scene", "shake");
                Curves.Set(shake.keys, start, new[] { move.shake }, "", Interp.Constant);
                Curves.Set(shake.keys, end, new[] { 0f }, "", Interp.Constant);
            }
        }

        public static Clip AddMotion(VideoProject p, int actor, string id, int start, float speed = 1, bool mirror = false)
        {
            var m = MotionLibrary.Get(id);
            var clip = new Clip
            {
                actor = actor, kind = "motion", id = id, start = start, length = Mathf.Max(1, p.Frame(m.length / speed)),
                speed = speed, mirror = mirror, blend = p.Frame(0.4), parts = m.parts,
            };
            p.clips.RemoveAll(c => c.actor == actor && c.start == start);
            p.clips.Add(clip);
            Curves.Set(p.Get("actor" + actor, "expression").keys, start, null, m.expression, Interp.Constant);
            return clip;
        }

        static Template T(string id, string name, float seconds, string description, string motions, string cameras,
            string lighting, string background, string filter = "natural", string effects = "", float wind = 0, bool pair = false, bool loop = false, bool vertical = false) =>
            new Template
            {
                id = id, name = name, seconds = seconds, description = description, motions = motions, cameras = cameras,
                lighting = lighting, background = background, filter = filter, effects = effects, wind = wind, pair = pair, loop = loop, vertical = vertical,
            };

        public static readonly List<Template> Templates = new List<Template>
        {
            T("avatar_intro", "アバター紹介", 15, "全身・顔・衣装・後ろ姿を順番に見せる", "idle@0 peace@4 intro_turn@7 bye@11", "front_full@0:4 front_bust@4:3 outfit@7:4 face_to_full@11:4", "soft_studio", "studio_white"),
            T("outfit_showcase", "衣装紹介", 15, "衣装と背面を見せる", "show_outfit@0 show_sleeve@5 slow_spin@9", "outfit@0:5 accessory@5:4 front_full@9:6", "soft_studio", "product"),
            T("hair_showcase", "髪型紹介", 12, "周囲を回りながら風で髪を揺らす", "idle@0 swing_hair@4 hair_ear@8", "hair@0:8 front_bust@8:4", "soft_studio", "gradient_two", wind: 0.5f),
            T("cute_portrait", "かわいいポートレート", 12, "笑顔・ピース・ウインク・手振り", "blink_smile@0 peace@2 wink@5 wave_hand@7.5", "front_bust@0:5 zoom_out@5:7", "soft_studio", "pink_studio", "pastel"),
            T("cinematic", "映画風ポートレート", 15, "映画風の光とゆっくりしたカメラ", "idle@0 hair_touch@5 tilt@10", "cinema@0:8 zoom_in@8:7", "cinematic", "sunset_room", "cinematic", "letterbox=1"),
            T("spring", "春の思い出", 12, "桜の中で振り返って微笑む", "look_back@0 tilt@5 wave_hand@8", "follow_back@0:6 zoom_out@6:6", "morning", "sakura", "pale_pink", "sakura=0.7", 0.35f),
            T("neon", "ネオンの夜", 12, "ネオンと逆光のクールなカット", "point_accessory@0 swing_hair@4 idle@8", "spiral@0:8 eyes@8:4", "neon", "neon", "night", "lightLeak=0.3"),
            T("turntable", "ターンテーブル", 10, "360度回転で確認する", "breathe@0", "full_orbit@0:10", "product", "studio_gray"),
            T("wallpaper", "壁紙ループ", 8, "呼吸・まばたき・髪の揺れのループ", "breathe@0 breathe@4", "front_bust@0:8", "soft_studio", "gradient_multi", "pastel", "orbs=0.4", 0.2f, loop: true),
            T("vertical_short", "縦型ショート", 9, "9:16の短い動画", "wave_hand@0 double_peace@3 heart@6", "face_to_full@0:3 front_bust@3:3 zoom_in@6:3", "soft_studio", "pastel_dots", "pastel", vertical: true),
            T("approach", "近づいてごあいさつ", 10, "歩いて近づき、あいさつする", "approach@0 bow@3.5 bye@6.5", "front_full@0:6 zoom_in@6:4", "morning", "flower_field"),
            T("snow", "雪の日", 12, "雪の中で空を見上げる", "idle@0 cheek@4 shy@8", "zoom_in@0:6 front_bust@6:6", "moonlight", "snow", "cool", "snow=0.7", 0.25f),
            T("night", "星空", 12, "星空の下で静かに", "idle@0 hair_ear@5 wave_hand@8", "slide_lr@0:6 zoom_out@6:6", "moonlight", "night_sky", "night", "stars=0.8 sparkle=0.3"),
            T("summer", "夏の海", 10, "走って跳ねる", "skip@0 jump@4 double_peace@6.5", "front_full@0:4 slide_rl@4:6", "sunset", "beach", "clear_blue", "clouds=0.5", 0.45f),
            T("autumn", "秋の散歩", 12, "落ち葉の中を歩く", "walk@0 look_back@5 hair_touch@9", "slide_lr@0:5 follow_back@5:7", "sunset", "autumn", "warm", "leaves=0.6", 0.4f),
            T("dream", "夢の中", 12, "泡と光の中で", "idle@0 heart@4 spin_turn@8", "half_orbit@0:8 zoom_in@8:4", "fantasy", "fantasy_night", "yume", "bubbles=0.6 orbs=0.5"),
            T("phone_vlog", "スマホ風", 10, "手持ちカメラ風", "wave_hand@0 cat@4 peace@7", "phone@0:5 selfie@5:5", "natural", "plush_room", "natural", vertical: true),
            T("dance_like", "元気いっぱい", 10, "跳ねて回る", "jump@0 spin_turn@2.5 double_peace@5 jump@8", "front_full@0:5 half_orbit@5:5", "high_key", "gradient_multi", "punch", "petals=0.5"),
            T("rain", "雨の日", 10, "雨の中で物思い", "idle@0 look_around@3", "cinema@0:10", "moonlight", "night_sky", "cinematic", "rain=0.6 letterbox=1", 0.3f),
            T("greeting", "8秒ごあいさつ", 8, "立つ・見る・微笑む・手を上げる・ピース・手を振る", "greeting@0", "front_bust@0:4 zoom_out@4:4", "soft_studio", "blue_studio"),
            T("pair_movie", "2人の動画", 15, "並んで見つめ合い、ハートを作って手を振る", "pair_line@0 pair_gaze@4 pair_heart@8 pair_wave@12", "front_full@0:4 between@4:4 front_bust@8:4 zoom_out@12:3", "soft_studio", "pink_studio", "pastel", pair: true),
            T("friends_movie", "友だち動画", 12, "ハイタッチして肩を組み、ピース", "pair_high_five@0 pair_shoulder@4 pair_peace@8", "pair_orbit@0:4 front_bust@4:4 zoom_in@8:4", "high_key", "gradient_two", "punch", pair: true),
        };

        /// <summary>テンプレートを適用する。適用後はすべて普通のキーと区間として編集できる。</summary>
        public static void ApplyTemplate(VideoProject p, Template t, Subject subject, float[] heights, float[] legs)
        {
            p.title = t.name;
            p.frames = p.Frame(t.seconds);
            p.tracks.Clear(); p.clips.Clear(); p.contacts.Clear(); p.cuts.Clear(); p.markers.Clear(); p.audio.RemoveAll(a => a.lipActor >= 0 && a.path.Length == 0);
            p.loopStart = 0; p.loopEnd = t.loop ? p.frames : 0;
            var state = p.baseState;
            state.lighting = LightingLibrary.Get(t.lighting).make();
            state.post = FilterLibrary.Get(t.filter).make();
            state.background = new BackgroundState { id = t.background };
            state.wind = new WindState { sources = new List<WindSource> { new WindSource { yaw = 90, strength = t.wind } } };
            foreach (var actor in state.actors) if (t.wind > 0) actor.physics.enabled = true;
            if (t.vertical) { p.output.width = 1080; p.output.height = 1920; }
            else { p.output.width = 1920; p.output.height = 1080; }
            // 横長で全身が入るように撮る。縦長はより引かなくてよい
            var count = state.actors.Count;
            foreach (var part in t.motions.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var s = part.Split('@');
                var start = p.Frame(float.Parse(s[1], System.Globalization.CultureInfo.InvariantCulture));
                if (t.pair && count > 1) DuoMotions.Add(p, DuoMotions.Get(s[0]), start, heights, legs);
                else for (int i = 0; i < count; i++) AddMotion(p, i, s[0].StartsWith("pair_") ? "wave_hand" : s[0], start);
            }
            foreach (var part in t.cameras.Split(' '))
            {
                var s = part.Split('@', ':');
                var c = CultureFloat(s[2]);
                AddMove(p, 0, Move(s[0]), p.Frame(CultureFloat(s[1])), Mathf.Max(1, p.Frame(c) - 1), subject);
            }
            foreach (var part in t.effects.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var s = part.Split('=');
                Curves.Set(p.Get("scene", s[0]).keys, 0, new[] { CultureFloat(s[1]) });
            }
            if (!t.loop)
            {
                var fade = p.Get("scene", "fadeBlack");
                Curves.Set(fade.keys, 0, new[] { 1f }); Curves.Set(fade.keys, p.Frame(0.5), new[] { 0f });
                Curves.Set(fade.keys, p.frames - p.Frame(0.6), new[] { 0f }); Curves.Set(fade.keys, p.frames - 1, new[] { 1f });
            }
        }

        static float CultureFloat(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
    }
}

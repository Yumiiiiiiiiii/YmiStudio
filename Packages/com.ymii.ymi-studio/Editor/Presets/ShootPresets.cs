using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public class ShootPreset
    {
        public string id, name, pose, expression, background, lighting, filter, framing, prop;
        public string[] tags;
        public float yaw = float.NaN, pitch = float.NaN, focal, exposure, dof = -1;

        /// <summary>アバターと手動の小物配置以外を置き換える。</summary>
        public void Apply(ShotState s, int actorIndex = 0)
        {
            ShotPresets.SetPose(s.actors[actorIndex], pose, prop);
            s.actors[actorIndex].expressionId = expression;
            s.actors[actorIndex].shapes.Clear();
            ShotPresets.SetBackground(s, background);
            s.lighting = LightingLibrary.Get(lighting).make();
            s.post = FilterLibrary.Get(filter).make();
            s.post.exposure += exposure;
            if (dof >= 0) s.post.dof = dof;
            Framing.ApplyPreset(s.camera, framing);
            if (focal > 0) s.camera.focalLength = focal;
            if (!float.IsNaN(yaw)) s.camera.yaw = yaw;
            if (!float.IsNaN(pitch)) s.camera.pitch = pitch;
        }
    }

    public static class ShotPresets
    {
        /// <summary>ポーズを切り替え、推奨小物と手の上書きを整える。</summary>
        public static void SetPose(ActorState actor, string poseId, string prop = null)
        {
            var pose = PoseLibrary.Get(poseId);
            actor.poseId = pose.id;
            actor.userPose = null;
            actor.boneOffsets.Clear();
            actor.handLeft = actor.handRight = "";
            actor.handLeftOffset = actor.handRightOffset = actor.footLeftOffset = actor.footRightOffset = Vector3.zero;
            actor.props.Clear();
            var def = PropLibrary.Get(prop ?? pose.prop);
            if (def == null || def.furniture) return;
            var attach = pose.propHand == 2 ? PropAttach.BothHands
                : (int)((pose.propHand == 1) != actor.mirror ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            actor.props.Add(new PropState { id = def.id, attach = attach });
        }

        public static void SetBackground(ShotState s, string id)
        {
            var image = s.background.imagePath;
            s.background = new BackgroundState { id = id, imagePath = image };
        }

        static ShootPreset P(string id, string name, string tags, string background, string lighting, string pose, string expression,
            string filter, string framing, float focal = 0, float yaw = float.NaN, float pitch = float.NaN, string prop = null, float exposure = 0, float dof = -1) =>
            new ShootPreset
            {
                id = id, name = name, tags = tags.Split(' '), background = background, lighting = lighting, pose = pose,
                expression = expression, filter = filter, framing = framing, focal = focal, yaw = yaw, pitch = pitch, prop = prop,
                exposure = exposure, dof = dof
            };

        public static readonly List<ShootPreset> All = new List<ShootPreset>
        {
            P("spring_blossom", "Spring Blossom", "かわいい 季節 清楚 透明感", "sakura", "natural", "hair_touch", "gentle", "pale_pink", "upper", 85),
            P("sweet_pink", "Sweet Pink", "かわいい SNS", "hearts", "soft_studio", "double_heart", "shy_smile", "pastel", "waist"),
            P("midnight_neon", "Midnight Neon", "かっこいい サイバー ダーク", "neon", "neon", "over_shoulder", "cool", "night", "waist", 70),
            P("morning_light", "Morning Light", "透明感 日常 自然体", "window_side", "morning", "stretch", "relieved", "warm", "thigh"),
            P("white_studio", "White Studio", "BOOTH 清楚", "studio_white", "product", "natural_stand", "smile", "natural", "full", 85, exposure: 0, dof: 0),
            P("dreamy_sky", "Dreamy Sky", "幻想的 夢", "fluffy_clouds", "soft_studio", "float", "serene", "yume", "full", 70),
            P("cozy_room", "Cozy Room", "日常 エモい 自然体", "living", "window", "sofa_relax", "gentle", "warm", "full", 70, prop: "mug"),
            P("summer_memory", "Summer Memory", "季節 透明感 元気 エモい", "beach", "natural", "look_back", "big_smile", "clear_blue", "thigh", 70),
            P("autumn_cafe", "Autumn Cafe", "季節 日常 エモい", "cafe", "window", "chin_rest", "serene", "film", "waist", 70),
            P("winter_night", "Winter Night", "季節 エモい 透明感", "snow", "night_city", "cheek_one", "smile", "clear_blue", "bust"),
            P("sns_icon_peace", "アイコン・ピース", "SNSアイコン かわいい", "gradient_two", "anime", "face_peace", "wink_r", "anime", "icon"),
            P("sns_icon_cheek", "アイコン・ほおづえ", "SNSアイコン かわいい 清楚", "pastel_dots", "soft_studio", "cheek_one", "gentle", "soft", "icon"),
            P("sns_icon_cool", "アイコン・クール", "SNSアイコン かっこいい", "radial_spot", "three_point", "chin_hand", "cool", "punch", "icon"),
            P("booth_front", "BOOTH 正面全身", "BOOTH", "product", "product", "natural_stand", "smile", "natural", "product", 85, 0, 0, dof: 0),
            P("booth_angle", "BOOTH 斜め全身", "BOOTH かっこいい", "studio_white", "product", "diagonal", "cool", "natural", "full", dof: 0),
            P("booth_hip", "BOOTH 衣装紹介", "BOOTH 元気", "studio_gray", "three_point", "hand_on_hip", "smug", "natural", "full", dof: 0),
            P("cat_time", "にゃんこタイム", "かわいい SNS", "pink_studio", "pink_blue", "cat_paws", "cat", "yume", "waist"),
            P("sweets_party", "スイーツパーティー", "かわいい 元気", "sweets", "anime", "one_peace", "big_smile", "anime", "waist"),
            P("plush_room", "ぬいぐるみの部屋", "かわいい 日常", "plush_room", "soft_studio", "hug_plush", "cat", "soft", "thigh", 70),
            P("starry_wish", "Starry Wish", "幻想的 夢 かわいい", "star_moon", "moonlight", "shy_hide", "shy_smile", "yume", "bust", exposure: 0.05f),
            P("aurora", "Aurora Night", "幻想的 透明感", "fantasy_night", "fantasy", "look_sky", "serene", "natural", "thigh", 70),
            P("flower_garden", "Flower Garden", "清楚 季節 透明感", "flower_field", "natural", "hold_bouquet", "gentle", "natural", "waist"),
            P("flower_bride", "花に包まれて", "清楚 かわいい", "flower_room", "high_key", "hands_front", "relieved", "pastel", "thigh"),
            P("cyber_point", "Cyber Target", "サイバー かっこいい", "cyber", "neon", "point_camera", "smug", "punch", "waist", 85, exposure: 0.1f),
            P("game_night", "ゲーム部屋の夜", "サイバー 日常", "gaming", "pink_blue", "head_tilt", "question", "night", "bust"),
            P("sunset_emotion", "夕暮れの部屋", "エモい ダーク 日常", "sunset_room", "sunset", "shoulder_hand", "teary", "film", "bust"),
            P("golden_hour", "Golden Hour", "エモい 季節 かっこいい", "sunset_sky", "backlight", "wind", "serene", "cinematic", "thigh", exposure: 0.15f),
            P("classroom", "放課後", "日常 季節 エモい 清楚", "classroom", "sunset", "lean_peek", "smile", "film", "waist"),
            P("library", "図書館の午後", "清楚 日常 エモい", "library", "window", "hair_ear", "serene", "warm", "bust", exposure: 0.1f),
            P("antique_doll", "Antique Doll", "ダーク 清楚 幻想的", "antique", "low_key", "hands_back", "expressionless", "cinematic", "thigh", exposure: 0.2f),
            P("monochrome", "Monochrome", "かっこいい ダーク エモい", "concrete", "cinematic", "arms_crossed", "cool", "mono", "waist"),
            P("mode_shoot", "モード誌風", "かっこいい", "geometric", "three_point", "contrapposto", "cool", "punch", "thigh"),
            P("glass_day", "ガラスの午後", "透明感 清楚 自然体", "glass", "high_key", "walk", "smile", "clear_blue", "full", 70),
            P("forest_fairy", "森の妖精", "幻想的 自然体", "forest", "backlight", "reach", "gentle", "soft", "bust", exposure: 0.05f),
            P("autumn_walk", "紅葉さんぽ", "季節 元気 自然体", "autumn", "sunset", "skip", "closed_smile", "warm", "full", 70),
            P("snow_gift", "冬の贈りもの", "季節 かわいい", "snow", "soft_studio", "hold_gift", "shy_smile", "clear_blue", "waist"),
            P("rainbow_jump", "Rainbow Jump", "元気 かわいい 夢", "yume_kawaii", "pink_blue", "jump", "big_smile", "pastel", "full", 70),
            P("phone_wall", "スマホ壁紙", "SNS 透明感", "blue_sky", "natural", "diagonal", "smile", "clear_blue", "phone"),
            P("selfie_day", "自撮り日和", "SNS 日常 かわいい", "bedroom", "window", "selfie", "wink_r", "pale_pink", "selfie"),
            P("portrait_white", "清楚ポートレート", "清楚 透明感", "blue_studio", "high_key", "head_tilt", "gentle", "soft", "bust", 105),
        };

        public static ShootPreset Get(string id) => All.FirstOrDefault(p => p.id == id) ?? All[0];
    }
}

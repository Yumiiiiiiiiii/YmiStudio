using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public static partial class PoseLibrary
    {
        public static readonly string[] Categories = { "自然体", "かわいい", "クール", "座り", "撮影向け", "動き" };

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        static ArmSpec Arm(Anchor anchor, Vector3 offset, Vector3 elbow, Vector3 fingers, Vector3 palm, string hand) =>
            new ArmSpec(anchor, offset, elbow, fingers, palm, hand);

        // ---- よく使う腕 ----
        static ArmSpec Down(float open = 0.2f, float front = 0.04f, string hand = "relaxed") =>
            Arm(Anchor.Shoulder, V(open, -0.96f, front), V(0.5f, -0.1f, -0.8f), V(0.05f, -1, 0.05f), V(-1, 0, 0), hand);
        static ArmSpec Behind() =>
            Arm(Anchor.Waist, V(0.04f, -0.08f, -0.34f), V(1, -0.2f, -0.3f), V(-0.7f, -0.7f, 0), V(0, 0, -1), "relaxed");
        static ArmSpec FrontClasp(float x = 0.03f) =>
            Arm(Anchor.Waist, V(x, -0.2f, 0.3f), V(1, -0.2f, -0.2f), V(-0.75f, -0.65f, 0.1f), V(-0.1f, 0.1f, -1), "relaxed");
        static ArmSpec OnHip() =>
            Arm(Anchor.Waist, V(0.34f, -0.02f, 0.02f), V(1, 0, -0.35f), V(-0.45f, -0.6f, 0.65f), V(-1, -0.2f, 0), "flat");
        static ArmSpec PeaceFace(string hand = "peace") =>
            Arm(Anchor.Head, V(0.74f, -0.72f, 0.62f), V(0.4f, -1, 0.15f), V(0.14f, 1, 0.02f), V(-0.1f, 0, 1), hand);
        static ArmSpec Cheek() =>
            Arm(Anchor.Head, V(0.55f, -0.98f, 0.5f), V(0.3f, -1, 0.25f), V(-0.08f, 1, -0.05f), V(-1, 0, -0.35f), "cheek");
        static ArmSpec Paw(float x = 0.62f, float y = -0.62f) =>
            Arm(Anchor.Head, V(x, y, 0.72f), V(0.5f, -1, 0.1f), V(-0.25f, 0.8f, 0.55f), V(-0.15f, -0.35f, 0.92f), "paw");
        static ArmSpec ChestHeart() =>
            Arm(Anchor.Chest, V(0.21f, 0.07f, 0.46f), V(1, -0.7f, 0), V(-0.85f, 0.35f, 0.15f), V(-0.15f, -0.55f, -0.82f), "heart_half");
        static ArmSpec Sway(float open) =>
            Arm(Anchor.Shoulder, V(open, -0.82f, 0.08f), V(0.3f, 0, -1), V(0.7f, -0.7f, 0.1f), V(0, -1, 0.1f), "relaxed");

        static PoseDef P(string id, string name, string category, string tags, string expression, string framing) =>
            new PoseDef { id = id, name = name, category = category, tags = tags.Split(' '), expression = expression, framing = framing };

        static PoseDef With(this PoseDef p, ArmSpec left, ArmSpec right) { p.left = left; p.right = right; return p; }
        static PoseDef Body(this PoseDef p, float yaw = 0, Vector3 hips = default, Vector3 spine = default, Vector3 chest = default,
            Vector3 neck = default, Vector3 head = default, Vector3 hipsOffset = default)
        { p.bodyYaw = yaw; p.hips = hips; p.spine = spine; p.chest = chest; p.neck = neck; p.head = head; p.hipsOffset = hipsOffset; return p; }
        static PoseDef Legs(this PoseDef p, LegSpec left, LegSpec right) { p.legL = left; p.legR = right; return p; }
        static PoseDef Prop(this PoseDef p, string prop, int hand = 1) { p.prop = prop; p.propHand = hand; return p; }
        static PoseDef Seat(this PoseDef p, float height, string prop) { p.seatHeight = height; p.prop = prop; return p; }

        static LegSpec Leg(float x, float y, float z) => new LegSpec(x, y, z);
        static LegSpec Relaxed() => new LegSpec(0.02f, 0, 0.09f).Knee(-0.12f, 0, 1).Turn(14);
        static LegSpec Weight() => new LegSpec(-0.04f, 0, -0.01f);
        static LegSpec SitLeg(float x, float z, float kneeIn = -0.05f) => new LegSpec(x, 0, z).Knee(kneeIn, 0.3f, 1);

        static List<PoseDef> Build() => new List<PoseDef>
        {
            // ---- 自然体 ----
            P("natural_stand", "自然な立ち姿", "自然体", "清楚 自然体 BOOTH", "smile", "full")
                .Body(yaw: 12, hips: V(0, 0, -5), spine: V(0, -3, 3), chest: V(0, -4, 3), head: V(2, -6, 7), hipsOffset: V(-0.035f, -0.008f, 0))
                .With(Down(0.17f, 0.1f), Arm(Anchor.Shoulder, V(0.24f, -0.94f, -0.05f), V(0.6f, -0.1f, -0.8f), V(-0.05f, -1, 0.1f), V(-1, 0, 0.1f), "relaxed"))
                .Legs(Weight(), Leg(-0.01f, 0, 0.13f).Knee(-0.18f, 0, 1).Turn(18)),
            P("contrapposto", "片足重心", "自然体", "自然体 清楚 SNS", "smile", "thigh")
                .Body(yaw: 16, hips: V(0, 0, -6), spine: V(0, -5, 5), chest: V(0, -6, 3), head: V(2, -8, 7), hipsOffset: V(-0.05f, -0.01f, 0))
                .With(Down(0.24f), OnHip()).Legs(Weight(), Relaxed()),
            P("look_back", "振り返り", "自然体", "エモい 透明感 季節", "gentle", "thigh")
                .Body(yaw: 128, spine: V(0, -14, 0), chest: V(0, -20, 0), neck: V(0, -26, 0), head: V(4, -34, -8))
                .With(Down(0.2f, -0.05f), FrontClasp(0.1f)).Legs(Weight(), Leg(0.03f, 0, 0.12f).Turn(18)),
            P("hair_ear", "髪を耳にかける", "自然体", "清楚 透明感 エモい", "serene", "bust")
                .Body(yaw: -22, chest: V(0, 4, -2), head: V(8, 14, -10))
                .With(Down(), Arm(Anchor.Head, V(0.74f, -0.45f, 0.34f), V(0.75f, -0.75f, 0.2f), V(-0.18f, 0.8f, -0.56f), V(-1, 0, -0.1f), "cheek")),
            P("hair_touch", "髪を触る", "自然体", "自然体 かわいい エモい 季節", "gentle", "upper")
                .Body(yaw: 14, spine: V(0, -3, -3), head: V(3, -8, 9))
                .With(Down(0.26f), Arm(Anchor.Head, V(0.72f, -0.85f, 0.42f), V(0.35f, -1, 0.15f), V(-0.35f, 0.92f, -0.15f), V(-0.85f, 0, -0.5f), "cheek")),
            P("stretch", "背伸び", "自然体", "朝 日常 自然体", "relieved", "thigh")
                .Body(yaw: -12, spine: V(-6, 0, 3), chest: V(-9, 0, 3), head: V(-6, 6, 7))
                .With(Arm(Anchor.Head, V(1.05f, 1.0f, -0.3f), V(1, -0.3f, -0.2f), V(-0.35f, 0.94f, 0), V(0.2f, 0, 1), "open"),
                      Arm(Anchor.Head, V(0.8f, 1.2f, -0.25f), V(1, -0.3f, -0.2f), V(-0.5f, 0.87f, 0), V(0.2f, 0, 1), "open"))
                .Legs(Weight(), Relaxed()),
            P("hands_front", "軽く手を組む", "自然体", "清楚 自然体 BOOTH", "smile", "waist")
                .Body(yaw: -10, head: V(3, 8, 6)).With(FrontClasp(0.02f), FrontClasp(0.05f)).Legs(Weight(), Relaxed()),
            P("hands_back", "後ろで手を組む", "自然体", "清楚 かわいい 透明感", "gentle", "thigh")
                .Body(yaw: -18, spine: V(2, 0, -3), chest: V(-6, 6, 0), head: V(2, 14, 10))
                .With(Behind(), Behind()).Legs(Weight(), Leg(-0.01f, 0, 0.12f).Knee(-0.2f, 0, 1).Turn(10)),
            P("walk", "歩き出し", "自然体", "自然体 日常 元気", "smile", "full")
                .Body(yaw: 24, chest: V(3, -8, 0), head: V(0, -18, 3))
                .With(Sway(0.2f), Arm(Anchor.Shoulder, V(0.2f, -0.88f, -0.3f), V(0.3f, 0, -1), V(0.1f, -1, -0.3f), V(-1, 0, 0), "relaxed"))
                .Legs(Leg(0.0f, 0.0f, 0.24f).Turn(4), Leg(-0.02f, 0.07f, -0.24f).Turn(4, 30)),
            P("look_sky", "空を見上げる", "自然体", "透明感 エモい 幻想的 季節", "serene", "thigh")
                .Body(yaw: 48, spine: V(-3, 0, 0), chest: V(-7, 0, 0), neck: V(-12, -8, 0), head: V(-20, -12, -6))
                .With(Behind(), Behind()).Legs(Weight(), Relaxed()),
            P("lean_peek", "前かがみで覗く", "自然体", "かわいい 元気 SNS", "big_smile", "waist")
                .Body(spine: V(14, 0, -3), chest: V(13, 0, -3), neck: V(-12, 0, 4), head: V(-14, 0, 9), hipsOffset: V(0, -0.02f, -0.1f))
                .With(Behind(), Behind()).Legs(Weight(), Relaxed()),
            P("shoulder_hand", "肩に手を添える", "自然体", "清楚 エモい", "serene", "bust")
                .Body(yaw: 28, head: V(5, -18, -9))
                .With(Down(), Arm(Anchor.Chest, V(-0.08f, -0.02f, 0.32f), V(0.7f, -1, 0.2f), V(-0.75f, 0.6f, -0.3f), V(-0.2f, -0.2f, -0.95f), "cheek")),

            // ---- かわいい ----
            P("double_peace", "両手ピース", "かわいい", "かわいい 元気 SNS", "big_smile", "bust")
                .Body(head: V(2, 0, 9), spine: V(0, 0, -3)).With(
                    Arm(Anchor.Head, V(0.6f, -0.86f, 0.55f), V(0.25f, -1, 0.2f), V(0.12f, 1, 0.05f), V(-0.15f, 0, 1), "peace"),
                    Arm(Anchor.Head, V(0.64f, -0.98f, 0.52f), V(0.3f, -1, 0.15f), V(0.22f, 1, 0.02f), V(-0.1f, 0, 1), "peace")),
            P("face_peace", "顔の横でピース", "かわいい", "かわいい SNS アイコン", "wink_r", "bust")
                .Body(yaw: -12, head: V(2, 8, 11), spine: V(0, 0, 3))
                .With(Down(), Arm(Anchor.Head, V(0.68f, -0.6f, 0.55f), V(0.35f, -1, 0.2f), V(-0.2f, 1, 0.05f), V(-0.15f, 0, 1), "peace")),
            P("one_peace", "片手ピース", "かわいい", "かわいい 元気 自然体", "big_smile", "waist")
                .Body(yaw: 14, hips: V(0, 0, -5), chest: V(0, -6, 4), head: V(0, -6, -7))
                .With(OnHip(), Arm(Anchor.Chest, V(0.5f, 0.12f, 0.5f), V(0.8f, -1, -0.1f), V(0.15f, 1, 0.1f), V(-0.1f, 0, 1), "peace"))
                .Legs(Weight(), Relaxed()),
            P("double_heart", "両手ハート", "かわいい", "かわいい SNS", "shy_smile", "bust")
                .Body(head: V(2, 0, 9), spine: V(3, 0, 0)).With(ChestHeart(), ChestHeart()),
            P("finger_heart", "指ハート", "かわいい", "かわいい SNS アイコン", "wink_l", "bust")
                .Body(yaw: -16, head: V(2, 12, 8))
                .With(Down(), Arm(Anchor.Chin, V(0.52f, -0.25f, 0.8f), V(0.4f, -1, 0.15f), V(-0.45f, 0.88f, 0.1f), V(-0.9f, -0.1f, 0.4f), "finger_heart")),
            P("cheek_one", "頬に手を添える", "かわいい", "かわいい 清楚 透明感 アイコン", "gentle", "bust")
                .Body(yaw: 12, head: V(5, -6, 13), neck: V(0, 0, 4))
                .With(Down(), Arm(Anchor.Head, V(0.6f, -0.9f, 0.4f), V(0.25f, -1, 0.25f), V(-0.3f, 0.95f, -0.08f), V(-1, 0, -0.35f), "cheek")),
            P("cheek_both", "両手で頬を包む", "かわいい", "かわいい 季節", "shy_smile", "bust")
                .Body(spine: V(5, 0, 0), head: V(4, 0, 7)).With(Cheek(), Cheek()),
            P("cat_paws", "猫の手", "かわいい", "かわいい 元気 SNS", "cat", "bust")
                .Body(spine: V(6, 0, -3), head: V(0, 0, 11)).With(Paw(0.72f, -0.75f), Paw(0.82f, -0.3f)),
            P("cat_one", "片手にゃん", "かわいい", "かわいい アイコン", "wink_r", "bust")
                .Body(yaw: -14, head: V(0, 10, 10)).With(Down(), Paw(0.78f, -0.45f)),
            P("wave", "小さく手を振る", "かわいい", "かわいい 元気 日常", "big_smile", "waist")
                .Body(yaw: -12, chest: V(0, 4, -3), head: V(0, 8, 9))
                .With(Down(), Arm(Anchor.Shoulder, V(0.55f, 0.05f, 0.42f), V(0.4f, -1, 0), V(0.22f, 1, 0), V(-0.05f, 0, 1), "open"))
                .Legs(Weight(), Relaxed()),
            P("head_tilt", "首をかしげる", "かわいい", "かわいい 清楚 自然体", "question", "bust")
                .Body(yaw: 8, spine: V(0, 0, 4), head: V(2, -4, 18), neck: V(0, 0, 5)).With(Behind(), Behind()),
            P("shy_hide", "照れ隠し", "かわいい", "かわいい エモい", "embarrassed", "bust")
                .Body(yaw: 16, spine: V(8, 0, 0), head: V(9, -10, -10))
                .With(Arm(Anchor.Chin, V(0.2f, -0.34f, 0.7f), V(0.55f, -1, 0.15f), V(-0.35f, 0.93f, -0.1f), V(-0.2f, 0, -1), "cheek"),
                      Arm(Anchor.Chin, V(0.26f, -0.44f, 0.66f), V(0.55f, -1, 0.15f), V(-0.4f, 0.91f, -0.1f), V(-0.2f, 0, -1), "cheek")),
            P("sleeve_mouth", "袖で口元を隠す", "かわいい", "かわいい 清楚", "shy_smile", "bust")
                .Body(yaw: -14, head: V(7, 8, 10))
                .With(Down(), Arm(Anchor.Chin, V(0.12f, -0.08f, 0.76f), V(0.5f, -1, 0.2f), V(-0.62f, 0.75f, 0), V(-0.1f, 0, -1), "paw")),
            P("chin_frame", "あご乗せポーズ", "かわいい", "かわいい アイコン SNS", "sparkle", "bust")
                .Body(spine: V(9, 0, 0), head: V(-4, 0, 8))
                .With(Arm(Anchor.Chin, V(0.24f, -0.54f, 0.52f), V(0.5f, -1, 0.2f), V(0.75f, 0.66f, 0), V(-0.35f, 0.9f, -0.25f), "cheek"),
                      Arm(Anchor.Chin, V(0.24f, -0.54f, 0.52f), V(0.5f, -1, 0.2f), V(0.75f, 0.66f, 0), V(-0.35f, 0.9f, -0.25f), "cheek")),
            P("shush", "内緒のポーズ", "かわいい", "かわいい かっこいい", "mischief", "bust")
                .Body(yaw: 10, spine: V(5, 0, 0), head: V(3, -6, 9))
                .With(Down(), Arm(Anchor.Chin, V(0.03f, -0.44f, 0.62f), V(0.5f, -1, 0.2f), V(-0.1f, 1, 0), V(-1, 0, -0.2f), "point")),

            // ---- クール ----
            P("arms_crossed", "腕組み", "クール", "かっこいい ダーク サイバー", "smug", "waist")
                .Body(yaw: -18, chest: V(-3, 0, 0), head: V(3, 16, 4))
                .With(Arm(Anchor.Chest, V(-0.2f, -0.12f, 0.36f), V(1, -0.5f, 0.1f), V(-0.7f, 0, -0.7f), V(0, 0.1f, -1), "hold"),
                      Arm(Anchor.Chest, V(-0.18f, -0.2f, 0.4f), V(1, -0.5f, 0.1f), V(-0.7f, 0.1f, -0.7f), V(0, -0.2f, -1), "hold"))
                .Legs(Weight(), Leg(0.08f, 0, 0.05f).Turn(14)),
            P("hand_on_hip", "腰に手を当てる", "クール", "かっこいい 元気 BOOTH", "smug", "thigh")
                .Body(yaw: -20, hips: V(0, 0, 6), spine: V(0, 4, -5), head: V(-2, 16, -4), hipsOffset: V(0.05f, -0.01f, 0))
                .With(OnHip(), Down(0.26f)).Legs(Relaxed(), Weight()),
            P("both_hips", "両手を腰に", "クール", "かっこいい 元気", "smug", "thigh")
                .Body(chest: V(-5, 0, 0), head: V(2, 0, 6)).With(OnHip(), OnHip())
                .Legs(Leg(0.07f, 0, 0).Turn(10), Leg(0.07f, 0, 0).Turn(10)),
            P("diagonal", "斜め立ち", "クール", "かっこいい 清楚 BOOTH", "cool", "full")
                .Body(yaw: 38, hips: V(0, 0, -4), head: V(2, -30, -3), chest: V(0, -5, 0))
                .With(Down(0.17f), Down(0.2f, -0.04f)).Legs(Weight(), Leg(0.04f, 0, 0.14f).Turn(12)),
            P("chin_hand", "顎に手を添える", "クール", "かっこいい 日常", "cool", "bust")
                .Body(yaw: -20, head: V(4, 16, -6))
                .With(Arm(Anchor.Chest, V(-0.18f, -0.2f, 0.36f), V(1, -0.4f, 0), V(-1, 0, 0.05f), V(0, -1, 0), "relaxed"),
                      Arm(Anchor.Chin, V(0.16f, -0.46f, 0.6f), V(0.25f, -1, 0.4f), V(-0.3f, 0.95f, 0), V(-0.5f, 0, -0.85f), "cheek")),
            P("pocket", "ポケットに手を", "クール", "かっこいい 自然体 エモい", "cool", "thigh")
                .Body(yaw: 24, spine: V(2, -4, 3), head: V(5, -16, -7))
                .With(Arm(Anchor.Waist, V(0.27f, -0.24f, 0.12f), V(0.9f, 0.1f, -0.6f), V(-0.2f, -0.95f, 0.2f), V(-0.8f, 0, -0.6f), "relaxed"),
                      Arm(Anchor.Waist, V(0.27f, -0.24f, 0.1f), V(0.9f, 0.1f, -0.6f), V(-0.2f, -0.95f, 0.2f), V(-0.8f, 0, -0.6f), "relaxed"))
                .Legs(Weight(), Relaxed()),
            P("wall_lean", "壁にもたれる", "クール", "かっこいい エモい", "cool", "full")
                .Body(yaw: 30, spine: V(-4, 0, 0), chest: V(-4, 0, 0), neck: V(8, 0, 0), head: V(5, -24, -6), hipsOffset: V(0, -0.03f, 0.04f))
                .With(Behind(), Behind())
                .Legs(Leg(0, 0, 0.18f), Leg(-0.1f, 0.12f, -0.06f).Knee(0.1f, 0, 1).Turn(8, 25)),
            P("over_shoulder", "肩越しに振り返る", "クール", "かっこいい ダーク エモい", "cool", "bust")
                .Body(yaw: 112, spine: V(0, -12, 0), chest: V(0, -18, 0), neck: V(0, -26, 0), head: V(5, -34, 4))
                .With(Down(), Down()),
            P("point_camera", "カメラを指差す", "クール", "かっこいい 元気 SNS", "smug", "bust")
                .Body(yaw: -16, chest: V(3, 10, 0), head: V(4, 8, -6))
                .With(OnHip(), Arm(Anchor.Shoulder, V(-0.02f, -0.06f, 0.92f), V(0.7f, -1, -0.2f), V(-0.02f, 0.02f, 1), V(-0.4f, -0.9f, 0), "point")),
            P("hair_flip", "髪をかき上げる", "クール", "かっこいい エモい ダーク", "cool", "bust")
                .Body(yaw: 16, chest: V(-4, 0, -3), head: V(-4, -10, -8))
                .With(Down(), Arm(Anchor.Head, V(0.42f, 0.28f, 0.3f), V(1, -0.2f, 0.25f), V(-0.45f, 0.5f, -0.72f), V(-0.4f, -0.85f, -0.2f), "cheek")),

            // ---- 座り ----
            P("chair_sit", "椅子に座る", "座り", "清楚 日常 BOOTH", "smile", "full")
                .Body(yaw: -52, spine: V(1, 0, 0), head: V(2, 14, 6)).Seat(0.55f, "chair")
                .With(Arm(Anchor.Hips, V(0.12f, 0.02f, 0.5f), V(1, -0.1f, -0.5f), V(-0.4f, -0.35f, 0.85f), V(0, -1, 0), "relaxed"),
                      Arm(Anchor.Hips, V(0.06f, 0.07f, 0.52f), V(1, -0.1f, -0.5f), V(-0.55f, -0.3f, 0.78f), V(0, -1, 0), "relaxed"))
                .Legs(SitLeg(0.05f, 0.4f, -0.16f), SitLeg(-0.06f, 0.44f, -0.16f)),
            P("sofa_relax", "ソファでくつろぐ", "座り", "日常 かわいい 自然体", "gentle", "full")
                .Body(yaw: 46, spine: V(-7, 0, 3), chest: V(-4, 0, 3), neck: V(6, 0, 0), head: V(5, -12, 9)).Seat(0.46f, "sofa")
                .With(Arm(Anchor.Hips, V(0.55f, 0.1f, -0.06f), V(0.8f, 0.1f, -0.8f), V(0.3f, -0.4f, 0.85f), V(0, -1, 0), "relaxed"),
                      Arm(Anchor.Hips, V(0.1f, 0.12f, 0.42f), V(1, -0.1f, -0.4f), V(-0.6f, -0.3f, 0.75f), V(0, -1, 0), "relaxed"))
                .Legs(SitLeg(-0.06f, 0.5f, -0.16f), SitLeg(0.05f, 0.44f, -0.16f)),
            P("floor_sit", "床に座る", "座り", "かわいい 日常 自然体", "smile", "full")
                .Body(yaw: -88, spine: V(-6, 0, 0), head: V(5, 58, 10)).Seat(0.07f, null)
                .With(Arm(Anchor.Hips, V(0.42f, -0.12f, -0.3f), V(0.6f, 0, -1), V(0.5f, -0.2f, -0.85f), V(0, -1, 0), "flat"),
                      Arm(Anchor.Hips, V(0.42f, -0.12f, -0.3f), V(0.6f, 0, -1), V(0.5f, -0.2f, -0.85f), V(0, -1, 0), "flat"))
                .Legs(Leg(-0.08f, 0, 0.6f).Knee(-0.1f, 1, 0.3f), Leg(-0.08f, 0, 0.72f).Knee(-0.1f, 1, 0.3f)),
            P("knees_hug", "体育座り", "座り", "かわいい エモい 日常", "serene", "full")
                .Body(yaw: 92, spine: V(8, 0, 0), chest: V(8, 0, 0), neck: V(-6, 0, 0), head: V(-2, -62, 12)).Seat(0.07f, null)
                .With(Arm(Anchor.Hips, V(-0.06f, 0.22f, 0.66f), V(1, -0.2f, 0), V(-0.9f, -0.1f, 0.4f), V(0, 0, -1), "relaxed"),
                      Arm(Anchor.Hips, V(-0.04f, 0.14f, 0.68f), V(1, -0.2f, 0), V(-0.9f, -0.1f, 0.4f), V(0, 0, -1), "relaxed"))
                .Legs(Leg(-0.03f, 0, 0.36f).Knee(0, 1, 0.45f), Leg(-0.03f, 0, 0.36f).Knee(0, 1, 0.45f)),
            P("side_sit", "横座り", "座り", "清楚 かわいい", "gentle", "full")
                .Body(yaw: -10, hips: V(0, 0, 8), spine: V(0, 0, -6), chest: V(0, 0, -4), head: V(4, 10, 8)).Seat(0.07f, null)
                .With(FrontClasp(0.02f), Arm(Anchor.Hips, V(0.52f, -0.17f, 0.04f), V(0.8f, 0, -0.6f), V(0.8f, -0.2f, 0.4f), V(0, -1, 0), "flat"))
                .Legs(Leg(0.3f, 0.02f, -0.1f).Knee(-0.6f, 0, 1).Turn(30, 30), Leg(-0.62f, 0.03f, -0.06f).Knee(0.7f, 0, 1).Turn(-60, 30)),
            P("chin_rest", "頬杖", "座り", "日常 エモい かわいい", "serene", "waist")
                .Body(spine: V(12, 0, 0), chest: V(10, 0, 0), neck: V(-10, 0, 0), head: V(-6, -8, 13)).Seat(0.55f, "table")
                .With(Arm(Anchor.Chin, V(0.38f, -0.5f, 0.52f), V(0.3f, -1, 0.55f), V(-0.12f, 1, -0.15f), V(-0.6f, 0.3f, -0.75f), "cheek"),
                      Arm(Anchor.Chin, V(0.38f, -0.5f, 0.52f), V(0.3f, -1, 0.55f), V(-0.12f, 1, -0.15f), V(-0.6f, 0.3f, -0.75f), "cheek"))
                .Legs(SitLeg(-0.01f, 0.4f, -0.14f), SitLeg(-0.01f, 0.4f, -0.14f)),
            P("desk_nap", "机に伏せる", "座り", "日常 エモい", "sleepy", "waist")
                .Body(spine: V(17, 0, 0), chest: V(14, 0, 4), neck: V(-10, 0, 6), head: V(-12, 0, 24)).Seat(0.5f, "table")
                .With(Arm(Anchor.Chin, V(-0.3f, -1.05f, 0.55f), V(1, -0.2f, 0.3f), V(-1, 0, 0.15f), V(0, -1, 0), "relaxed"),
                      Arm(Anchor.Chin, V(-0.2f, -1.2f, 0.75f), V(1, -0.2f, 0.3f), V(-1, 0, 0.1f), V(0, -1, 0), "relaxed"))
                .Legs(SitLeg(-0.01f, 0.36f, -0.14f), SitLeg(-0.01f, 0.36f, -0.14f)),
            P("stool_side", "スツールに腰掛ける", "座り", "かっこいい 清楚 BOOTH", "cool", "full")
                .Body(yaw: 42, spine: V(-2, -8, 0), head: V(2, -26, -5)).Seat(0.66f, "stool")
                .With(Arm(Anchor.Hips, V(0.34f, -0.05f, -0.05f), V(1, 0, -0.5f), V(0, -0.5f, 0.85f), V(0, -1, 0), "relaxed"),
                      Arm(Anchor.Hips, V(0.02f, 0.06f, 0.46f), V(1, -0.1f, -0.4f), V(-0.6f, -0.35f, 0.72f), V(0, -1, 0), "relaxed"))
                .Legs(SitLeg(0.02f, 0.5f), Leg(-0.02f, 0.14f, 0.28f).Knee(-0.05f, 0.3f, 1).Turn(6, 25)),

            // ---- 撮影向け ----
            P("selfie", "自撮り", "撮影向け", "SNS かわいい 日常", "wink_r", "selfie")
                .Body(yaw: -8, spine: V(0, 0, -4), head: V(0, 4, 12)).Prop("phone")
                .With(PeaceFace(), Arm(Anchor.Shoulder, V(0.68f, 0.14f, 0.66f), V(0.8f, -0.8f, 0), V(-0.15f, 0.8f, 0.55f), V(-0.35f, -0.1f, -0.93f), "phone")),
            P("mirror_selfie", "鏡越し撮影風", "撮影向け", "SNS 日常", "gentle", "thigh")
                .Body(yaw: -22, hips: V(0, 0, 5), head: V(3, 16, -8)).Prop("phone")
                .With(Down(0.24f), Arm(Anchor.Chin, V(0.55f, -0.2f, 1.1f), V(0.6f, -1, 0), V(-0.25f, 0.9f, 0.2f), V(0, 0, -1), "phone"))
                .Legs(Relaxed(), Weight()),
            P("hold_phone", "スマホを持つ", "撮影向け", "日常 自然体", "smile", "waist")
                .Body(yaw: 16, head: V(12, -6, 6)).Prop("phone")
                .With(Down(), Arm(Anchor.Chest, V(0.1f, -0.04f, 0.45f), V(0.7f, -1, -0.1f), V(-0.45f, 0.75f, 0.45f), V(-0.3f, 0.4f, -0.86f), "phone")),
            P("hold_camera", "カメラを構える", "撮影向け", "日常 エモい", "wink_l", "bust")
                .Body(yaw: -12, spine: V(5, 0, 0), head: V(3, 8, 8)).Prop("camera", 2)
                .With(Arm(Anchor.Chin, V(0.46f, -0.72f, 0.95f), V(0.6f, -1, 0), V(-0.35f, 0.9f, 0.15f), V(-1, 0, 0), "hold"),
                      Arm(Anchor.Chin, V(0.46f, -0.72f, 0.95f), V(0.6f, -1, 0), V(-0.35f, 0.9f, 0.15f), V(-1, 0, 0), "hold")),
            P("hold_bouquet", "花束を持つ", "撮影向け", "清楚 季節 かわいい 透明感", "gentle", "waist")
                .Body(yaw: -14, head: V(4, 10, 11)).Prop("bouquet", 2)
                .With(Arm(Anchor.Chest, V(0.1f, -0.34f, 0.45f), V(0.9f, -0.8f, -0.1f), V(-0.75f, 0.2f, 0.6f), V(-0.6f, 0.2f, -0.75f), "hold"),
                      Arm(Anchor.Chest, V(0.08f, -0.44f, 0.43f), V(0.9f, -0.8f, -0.1f), V(-0.8f, 0.05f, 0.6f), V(-0.6f, 0.4f, -0.7f), "hold")),
            P("hold_umbrella", "傘を持つ", "撮影向け", "季節 清楚 エモい", "gentle", "full")
                .Body(yaw: -14, head: V(2, 8, 7)).Prop("umbrella")
                .With(Behind(), Arm(Anchor.Chest, V(0.46f, -0.08f, 0.3f), V(0.8f, -1, -0.2f), V(-0.6f, 0.35f, 0.7f), V(-0.8f, 0, -0.6f), "fist"))
                .Legs(Weight(), Relaxed()),
            P("hold_drink", "飲み物を持つ", "撮影向け", "日常 季節 エモい", "gentle", "bust")
                .Body(yaw: 14, head: V(7, -8, 8)).Prop("drink", 2)
                .With(Arm(Anchor.Chin, V(0.28f, -0.82f, 0.82f), V(0.7f, -1, 0), V(-0.8f, 0.3f, 0.5f), V(-0.6f, 0.2f, -0.77f), "hold"),
                      Arm(Anchor.Chin, V(0.28f, -0.82f, 0.82f), V(0.7f, -1, 0), V(-0.8f, 0.3f, 0.5f), V(-0.6f, 0.2f, -0.77f), "hold")),
            P("hug_plush", "ぬいぐるみを抱える", "撮影向け", "かわいい 日常 夢", "cat", "waist")
                .Body(spine: V(3, 0, -4), head: V(8, 0, 14)).Prop("plush", 2)
                .With(Arm(Anchor.Chest, V(-0.06f, -0.14f, 0.5f), V(1, -0.6f, -0.1f), V(-0.9f, 0.05f, 0.35f), V(-0.2f, 0, -1), "hold"),
                      Arm(Anchor.Chest, V(-0.04f, -0.26f, 0.48f), V(1, -0.6f, -0.1f), V(-0.9f, 0.1f, 0.35f), V(-0.2f, 0.3f, -0.9f), "hold")),
            P("hold_gift", "プレゼントを差し出す", "撮影向け", "季節 かわいい", "shy_smile", "waist")
                .Body(spine: V(9, 0, 0), head: V(-3, 0, 12)).Prop("gift", 2)
                .With(Arm(Anchor.Chest, V(0.15f, -0.18f, 0.66f), V(1, -0.7f, -0.2f), V(-0.35f, 0.1f, 0.93f), V(-1, 0.25f, 0), "hold"),
                      Arm(Anchor.Chest, V(0.15f, -0.18f, 0.66f), V(1, -0.7f, -0.2f), V(-0.35f, 0.1f, 0.93f), V(-1, 0.25f, 0), "hold")),

            // ---- 動き ----
            P("jump", "ジャンプ", "動き", "元気 かわいい 季節", "big_smile", "full")
                .Body(chest: V(-7, 0, -5), head: V(-3, 0, 9))
                .With(Arm(Anchor.Shoulder, V(0.62f, 0.62f, 0.15f), V(0.5f, -0.6f, -0.6f), V(0.55f, 0.83f, 0), V(0, 0, 1), "open"),
                      Arm(Anchor.Shoulder, V(0.72f, 0.4f, 0.2f), V(0.5f, -0.6f, -0.6f), V(0.75f, 0.65f, 0), V(0, 0, 1), "peace"))
                .Legs(Leg(0.08f, 0.3f, -0.24f).Turn(10, 40), Leg(0.03f, 0.12f, 0.06f).Turn(10, 35))
                .Lift(0.3f),
            P("run_start", "走り出し", "動き", "元気 エモい", "big_smile", "full")
                .Body(yaw: 55, spine: V(9, 0, 0), chest: V(6, -10, 0), neck: V(-6, -12, 0), head: V(-8, -20, 4))
                .With(Arm(Anchor.Shoulder, V(0.16f, -0.45f, 0.6f), V(0.4f, -0.6f, -1), V(-0.1f, 0.4f, 0.9f), V(-1, 0, 0), "relaxed"),
                      Arm(Anchor.Shoulder, V(0.22f, -0.55f, -0.62f), V(0.4f, 0.2f, -1), V(0.1f, -0.5f, -0.85f), V(-1, 0, 0), "relaxed"))
                .Legs(Leg(0, 0.02f, 0.38f).Turn(3), Leg(0, 0.28f, -0.45f).Turn(3, 50)),
            P("skip", "スキップ", "動き", "元気 かわいい", "closed_smile", "full")
                .Body(yaw: -28, chest: V(-4, 6, 4), head: V(-2, 20, 10))
                .With(Sway(0.62f), Arm(Anchor.Shoulder, V(0.4f, -0.4f, 0.55f), V(0.6f, -0.8f, -0.3f), V(0.2f, 0.4f, 0.9f), V(0, -1, 0), "relaxed"))
                .Legs(Leg(0, 0.05f, 0.02f).Turn(8, 20), Leg(-0.02f, 0.3f, -0.26f).Knee(-0.05f, 0, 1).Turn(10, 45)).Lift(0.08f),
            P("turn", "ターン", "動き", "元気 透明感 幻想的", "gentle", "full")
                .Body(yaw: -58, spine: V(0, 16, -3), chest: V(-3, 14, -3), neck: V(0, 14, 0), head: V(0, 16, 9))
                .With(Sway(0.66f), Sway(0.5f))
                .Legs(Leg(-0.02f, 0, 0.03f).Turn(0, 0), Leg(0.0f, 0.15f, -0.2f).Turn(20, 40)),
            P("reach", "手を伸ばす", "動き", "エモい 幻想的 SNS", "gentle", "bust")
                .Body(yaw: -18, spine: V(7, 0, 0), chest: V(4, 14, 0), head: V(2, 8, 12))
                .With(Down(0.24f, -0.1f), Arm(Anchor.Shoulder, V(0.68f, -0.2f, 0.6f), V(0.6f, -1, -0.1f), V(0.05f, 0.1f, 1), V(-0.3f, 0.95f, 0), "open")),
            P("wind", "風になびく", "動き", "透明感 エモい 幻想的 季節", "serene", "thigh")
                .Body(yaw: 30, spine: V(-3, 0, -5), chest: V(-6, -6, -3), head: V(-8, -20, -10), hipsOffset: V(0.03f, 0, 0))
                .With(Arm(Anchor.Shoulder, V(0.52f, -0.8f, -0.26f), V(0.4f, 0.2f, -1), V(0.6f, -0.75f, -0.25f), V(0, -1, 0), "relaxed"),
                      Arm(Anchor.Head, V(0.82f, -0.5f, 0.1f), V(0.7f, -1, 0.2f), V(-0.3f, 0.8f, -0.5f), V(-1, 0, -0.1f), "cheek"))
                .Legs(Weight(), Relaxed()),
            P("float", "浮遊", "動き", "幻想的 夢 透明感", "serene", "full")
                .Body(yaw: -20, spine: V(2, 0, 5), chest: V(-6, 0, 4), head: V(-10, 14, 12))
                .With(Arm(Anchor.Shoulder, V(0.7f, -0.55f, 0.18f), V(0.3f, -0.3f, -1), V(0.8f, -0.4f, 0.2f), V(0, 1, 0.2f), "relaxed"),
                      Arm(Anchor.Shoulder, V(0.5f, -0.25f, 0.55f), V(0.6f, -1, -0.2f), V(0.3f, 0.35f, 0.9f), V(0, 1, 0), "relaxed"))
                .Legs(Leg(-0.04f, 0.12f, -0.16f).Turn(6, 40), Leg(-0.04f, 0.28f, -0.22f).Turn(8, 40)).Lift(0.06f),
        };

        static PoseDef Lift(this PoseDef p, float lift) { p.lift = lift; return p; }

        static List<PoseDef> all;
        public static List<PoseDef> All => all ?? (all = Build());
        public static PoseDef Get(string id) => id == MotionBase ? motionBase ?? (motionBase = BuildMotionBase()) : All.FirstOrDefault(p => p.id == id) ?? DuoPart(id) ?? All[0];

        /// <summary>動画モーションの土台になる立ち姿。写真の立ち姿を直しても動きが変わらないように分けてある。一覧には出さない。</summary>
        public const string MotionBase = "stand_base";
        static PoseDef motionBase;
        static PoseDef BuildMotionBase() =>
            P(MotionBase, "立ち姿(動き用)", "自然体", "自然体", "smile", "full")
                .Body(yaw: -8, head: V(0, 6, 3)).With(Down(), Down()).Legs(Weight(), Relaxed());
    }
}

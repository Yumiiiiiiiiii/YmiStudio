using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>2人ポーズ1件。位置は2人の平均身長を1とした値で、身長に合わせて広がる。</summary>
    public class DuoDef
    {
        public string id, name, category, framing, background = "", note = "身長差を問わず使えます";
        public string[] tags;
        public PoseDef a, b;
        public Vector3 placeA, placeB;                 // x, z, 向き(度)
        public float liftA, liftB, crouchA, crouchB;
        public float scaleB = 1f;
        public GazeMode gazeA = GazeMode.Camera, gazeB = GazeMode.Camera;
        public float camYaw, camPitch;
        public List<Contact> contacts = new List<Contact>();
    }

    public static partial class PoseLibrary
    {
        static Vector3 v(float x, float y, float z) => new Vector3(x, y, z);

        // ---- 2人用の腕。x は体の外側が+。内側(相手の側)へ伸ばすときは- ----
        static ArmSpec Rest() => Down();
        static ArmSpec Toward(float forward = 0.45f, float height = -0.35f, string hand = "relaxed") =>
            Arm(Anchor.Shoulder, v(0.05f, height, forward), v(0.8f, -0.8f, -0.2f), v(-0.2f, -0.2f, 0.95f), v(-1, 0, 0), hand);
        static ArmSpec Side(float height = -0.5f, string hand = "relaxed") =>
            Arm(Anchor.Shoulder, v(0.55f, height, 0.15f), v(0.3f, -0.3f, -1), v(0.8f, -0.5f, 0.2f), v(0, -1, 0), hand);
        static ArmSpec Over(float out_ = 0.35f, string hand = "relaxed") =>        // 相手の肩へ回す
            Arm(Anchor.Shoulder, v(out_, 0.08f, -0.05f), v(0.2f, -1, -0.3f), v(0.9f, -0.2f, 0.35f), v(0, -1, 0), hand);
        static ArmSpec Around(float height = -0.25f, string hand = "flat") =>      // 前に抱える
            Arm(Anchor.Shoulder, v(0.02f, height, 0.68f), v(1, -0.3f, -0.2f), v(-0.75f, 0, 0.66f), v(-0.3f, 0, -1), hand);
        static ArmSpec Wave() =>
            Arm(Anchor.Head, v(1.05f, -0.45f, 0.3f), v(0.5f, -1, 0), v(0.15f, 1, 0.05f), v(0, 0, 1), "open");
        static ArmSpec High() =>
            Arm(Anchor.Head, v(0.55f, 0.35f, 0.45f), v(0.6f, -1, 0), v(-0.2f, 1, 0.1f), v(-1, 0, 0.2f), "open");
        static ArmSpec Bump() =>
            Arm(Anchor.Chest, v(0.12f, 0.0f, 0.6f), v(0.8f, -0.8f, -0.1f), v(-0.3f, 0, 1), v(0, -1, 0), "fist");
        static ArmSpec PointSide() =>
            Arm(Anchor.Chest, v(-0.2f, 0.05f, 0.55f), v(0.9f, -0.6f, 0), v(-0.95f, 0.05f, 0.3f), v(0, -1, 0), "point");
        static ArmSpec Overhead() =>
            Arm(Anchor.Head, v(0.35f, 1.0f, 0.05f), v(1, 0, -0.2f), v(-0.95f, 0.3f, 0), v(0, -1, 0.2f), "heart_half");
        static ArmSpec HeartTop() =>       // 外側の腕を頭の上から中央へ
            Arm(Anchor.Head, v(-0.55f, 1.0f, 0.1f), v(1, 0.3f, -0.2f), v(-0.9f, -0.4f, 0), v(0, -1, 0.3f), "heart_half");
        static ArmSpec HeartBottom() =>    // 内側の手は胸の前で下の頂点
            Arm(Anchor.Waist, v(-0.25f, 0.2f, 0.5f), v(0.9f, -0.4f, -0.3f), v(-0.7f, -0.6f, 0.35f), v(0, 0.3f, 1), "heart_half");
        static ArmSpec Hold(float y = -0.2f, float z = 0.5f) =>
            Arm(Anchor.Chest, v(0.08f, y, z), v(0.9f, -0.8f, -0.1f), v(-0.6f, 0.2f, 0.75f), v(-0.8f, 0.3f, -0.5f), "hold");
        static ArmSpec Lap() =>
            Arm(Anchor.Hips, v(0.1f, 0.1f, 0.45f), v(1, -0.1f, -0.4f), v(-0.55f, -0.3f, 0.78f), v(0, -1, 0), "relaxed");

        static PoseDef Stand(float yaw = 0, Vector3 head = default, Vector3 spine = default, ArmSpec left = null, ArmSpec right = null)
        {
            var p = new PoseDef();
            p.Body(yaw: yaw, head: head, spine: spine).With(left ?? Rest(), right ?? Rest()).Legs(Weight(), Relaxed());
            return p;
        }

        static PoseDef Sit(float height, string prop, float yaw = 0, Vector3 head = default, Vector3 spine = default, ArmSpec left = null, ArmSpec right = null)
        {
            var p = Stand(yaw, head, spine, left ?? Lap(), right ?? Lap());
            if (height < 0.1f) p.Legs(Leg(-0.04f, 0, 0.66f).Knee(0, 1, 0.3f), Leg(-0.06f, 0, 0.72f).Knee(0, 1, 0.3f));
            else p.Legs(SitLeg(-0.02f, 0.42f), SitLeg(-0.02f, 0.42f));
            p.seatHeight = height; p.prop = prop;
            return p;
        }

        static DuoDef D(string id, string name, string category, string tags, string framing, PoseDef a, Vector3 placeA, PoseDef b, Vector3 placeB,
            string expressionA = "smile", string expressionB = "smile")
        {
            a.id = "duo_" + id + "_a"; b.id = "duo_" + id + "_b";
            a.bodyYaw = b.bodyYaw = 0;       // 向きは配置(place の z)で決める。二重に回さない
            a.name = name + " A"; b.name = name + " B";
            a.category = b.category = category;
            a.tags = b.tags = tags.Split(' ');
            a.framing = b.framing = framing;
            a.expression = expressionA; b.expression = expressionB;
            return new DuoDef { id = id, name = name, category = category, tags = tags.Split(' '), framing = framing, a = a, b = b, placeA = placeA, placeB = placeB };
        }

        static DuoDef Touch(this DuoDef d, int actor, Limb limb, BodyPoint point, float x = 0, float y = 0, float z = 0)
        {
            d.contacts.Add(new Contact { actor = actor, limb = limb, point = point, offset = v(x, y, z), pose = actor == 0 ? d.a.id : d.b.id });
            return d;
        }
        static DuoDef Look(this DuoDef d, GazeMode a, GazeMode b) { d.gazeA = a; d.gazeB = b; return d; }
        static DuoDef Cam(this DuoDef d, float yaw, float pitch = 0) { d.camYaw = yaw; d.camPitch = pitch; return d; }
        static DuoDef Set(this DuoDef d, string background) { d.background = background; return d; }
        static DuoDef Note(this DuoDef d, string note) { d.note = note; return d; }
        static DuoDef Raise(this DuoDef d, float a, float b) { d.liftA = a; d.liftB = b; return d; }
        static DuoDef Crouch(this DuoDef d, float a, float b) { d.crouchA = a; d.crouchB = b; return d; }

        // A は画面の右側(x が-)。A の右手と B の左手が内側になる。
        static List<DuoDef> BuildDuo()
        {
            const Limb L = Limb.LeftHand, R = Limb.RightHand;
            return new List<DuoDef>
            {
                // ---- 仲良し ----
                D("side_peace", "並んでピース", "仲良し", "定番 元気 SNS", "upper",
                    Stand(6, v(0, 0, -6), right: Rest(), left: PeaceFace()), v(-0.17f, 0, 6),
                    Stand(-6, v(0, 0, 6), left: Rest(), right: PeaceFace()), v(0.17f, 0, -6), "big_smile", "big_smile"),
                D("double_peace", "ダブルピース", "仲良し", "定番 元気", "upper",
                    Stand(6, v(0, 0, -5), left: PeaceFace(), right: PeaceFace()), v(-0.21f, 0, 6),
                    Stand(-6, v(0, 0, 5), left: PeaceFace(), right: PeaceFace()), v(0.21f, 0, -6), "big_smile", "wink_l"),
                D("back_to_back", "背中合わせ", "仲良し", "かっこいい 定番", "thigh",
                    Stand(-90, v(0, 65, 0), left: FrontClasp(), right: FrontClasp()), v(-0.08f, 0, -82),
                    Stand(90, v(0, -65, 0), left: FrontClasp(), right: FrontClasp()), v(0.08f, 0, 82), "cool", "smile"),
                D("shoulder_wrap", "肩を組む", "仲良し", "元気 友達", "waist",
                    Stand(4, v(0, 0, 8), right: Over(), left: PeaceFace()), v(-0.11f, 0, 4),
                    Stand(-4, v(0, 0, -8), left: Over(), right: Wave()), v(0.11f, -0.04f, -4), "big_smile", "big_smile")
                    .Touch(0, R, BodyPoint.RightShoulder, -0.15f, 0.05f, -0.05f),
                D("arm_link", "腕を組む", "仲良し", "友達 自然体", "thigh",
                    Stand(4, v(0, 0, 8), right: Toward(0.35f, -0.55f, "relaxed")), v(-0.13f, 0, 8),
                    Stand(-4, v(0, 0, -8), left: Around(-0.55f, "relaxed")), v(0.12f, 0.02f, -8))
                    .Touch(1, L, BodyPoint.RightForearm, 0, 0, 0.08f),
                D("hold_hands", "手をつなぐ", "仲良し", "定番 仲睦まじい", "full",
                    Stand(6, v(0, -10, 4), right: Side(-0.75f)), v(-0.2f, 0, 6),
                    Stand(-6, v(0, 10, -4), left: Side(-0.75f)), v(0.2f, 0, -6))
                    .Touch(0, R, BodyPoint.MeetLeft).Touch(1, L, BodyPoint.MeetRight),
                D("high_five", "ハイタッチ", "仲良し", "元気 動き", "waist",
                    Stand(55, v(0, -30, 0), right: High()), v(-0.24f, 0, 55),
                    Stand(-55, v(0, 30, 0), left: High()), v(0.24f, 0, -55), "big_smile", "big_smile")
                    .Touch(0, R, BodyPoint.MeetLeft).Touch(1, L, BodyPoint.MeetRight),
                D("fist_bump", "グータッチ", "仲良し", "元気 かっこいい", "waist",
                    Stand(48, v(0, -30, 0), right: Bump()), v(-0.25f, 0, 48),
                    Stand(-48, v(0, 30, 0), left: Bump()), v(0.25f, 0, -48), "smug", "big_smile")
                    .Touch(0, R, BodyPoint.MeetLeft).Touch(1, L, BodyPoint.MeetRight),
                D("wave_together", "一緒に手を振る", "仲良し", "元気 定番", "waist",
                    Stand(6, v(0, 0, -7), left: Wave()), v(-0.2f, 0, 6),
                    Stand(-6, v(0, 0, 7), right: Wave()), v(0.2f, 0, -6), "big_smile", "big_smile"),
                D("point_each", "お互いを指差す", "仲良し", "元気 SNS", "waist",
                    Stand(34, v(0, -26, -6), right: PointSide()), v(-0.27f, 0, 34),
                    Stand(-34, v(0, 26, 6), left: PointSide()), v(0.27f, 0, -34), "wink_r", "surprised"),

                // ---- かわいい ----
                D("big_heart", "2人で大きなハート", "かわいい", "定番 SNS", "thigh",
                    Stand(0, v(0, 0, 10), left: HeartTop(), right: HeartBottom()), v(-0.13f, 0, 0),
                    Stand(0, v(0, 0, -10), right: HeartTop(), left: HeartBottom()), v(0.13f, 0, 0), "big_smile", "big_smile")
                    .Touch(0, R, BodyPoint.MeetLeft, 0, -0.1f, 0.1f).Touch(1, L, BodyPoint.MeetRight, 0, -0.1f, 0.1f)
                    .Touch(0, L, BodyPoint.MeetRight, 0, 0.1f, 0).Touch(1, R, BodyPoint.MeetLeft, 0, 0.1f, 0),
                D("half_heart", "片手ずつでハート", "かわいい", "定番 SNS アイコン", "bust",
                    Stand(8, v(0, 0, 10), right: ChestHeart()), v(-0.14f, 0, 8),
                    Stand(-8, v(0, 0, -10), left: ChestHeart()), v(0.14f, 0, -8), "shy_smile", "smile")
                    .Touch(0, R, BodyPoint.MeetLeft, -0.06f, 0, 0).Touch(1, L, BodyPoint.MeetRight, 0.06f, 0, 0),
                D("finger_hearts", "2人で指ハート", "かわいい", "SNS アイコン", "bust",
                    Stand(8, v(0, 0, 8), left: Arm(Anchor.Chin, v(0.75f, -0.3f, 0.85f), v(0.6f, -1, 0.1f), v(-0.3f, 0.92f, 0.25f), v(-0.85f, -0.3f, -0.4f), "finger_heart")), v(-0.16f, 0, 8),
                    Stand(-8, v(0, 0, -8), right: Arm(Anchor.Chin, v(0.75f, -0.3f, 0.85f), v(0.6f, -1, 0.1f), v(-0.3f, 0.92f, 0.25f), v(-0.85f, -0.3f, -0.4f), "finger_heart")), v(0.16f, 0, -8), "wink_l", "wink_r"),
                D("cheek_to_cheek", "頬を寄せる", "かわいい", "定番 アイコン 仲睦まじい", "face",
                    Stand(6, v(0, 0, 16), spine: v(0, 0, 6), left: PeaceFace()), v(-0.1f, 0, 6),
                    Stand(-6, v(0, 0, -16), spine: v(0, 0, -6), right: PeaceFace()), v(0.1f, -0.015f, -6), "closed_smile", "big_smile"),
                D("head_pat", "頭を撫でる", "かわいい", "仲睦まじい", "upper",
                    Stand(35, v(8, 0, 0), right: Toward(0.45f, 0.25f, "flat")), v(-0.17f, 0, 35),
                    Stand(-10, v(6, 0, 6), left: FrontClasp(), right: FrontClasp()), v(0.12f, 0, -10), "gentle", "closed_smile")
                    .Touch(0, R, BodyPoint.HeadTop, 0, 0.05f, 0).Look(GazeMode.Partner, GazeMode.Camera).Note("Aが同じくらいか高いと自然です"),
                D("hold_face", "両手で相手の頬を包む", "かわいい", "仲睦まじい", "bust",
                    Stand(80, v(2, 0, 0), left: Toward(0.55f, 0.05f, "cheek"), right: Toward(0.55f, 0.05f, "cheek")), v(-0.14f, 0, 80),
                    Stand(-70, v(0, 25, 4), left: FrontClasp(), right: FrontClasp()), v(0.13f, 0, -70), "gentle", "shy_smile")
                    .Touch(0, L, BodyPoint.RightCheek, 0.05f, -0.28f, 0).Touch(0, R, BodyPoint.LeftCheek, -0.05f, -0.28f, 0).Look(GazeMode.Partner, GazeMode.Camera),
                D("poke_cheek", "頬をつつく", "かわいい", "仲良し いたずら", "bust",
                    Stand(20, v(0, -12, -6), right: Toward(0.45f, 0.02f, "point")), v(-0.17f, 0, 20),
                    Stand(-6, v(0, 0, -4)), v(0.13f, 0, -6), "mischief", "puff")
                    .Touch(0, R, BodyPoint.RightCheek, 0.12f, -0.05f, 0.05f).Look(GazeMode.Partner, GazeMode.Camera),
                D("head_lean", "頭を寄せる", "かわいい", "定番 仲睦まじい アイコン", "bust",
                    Stand(4, v(0, 0, 20), spine: v(0, 0, 7)), v(-0.095f, 0, 4),
                    Stand(-4, v(0, 0, -20), spine: v(0, 0, -7)), v(0.095f, -0.02f, -4), "gentle", "gentle"),
                D("peek_behind", "後ろから顔を出す", "かわいい", "仲良し SNS", "waist",
                    Stand(0, v(0, 0, -6), left: FrontClasp(), right: FrontClasp()), v(-0.03f, 0.08f, 0),
                    Stand(0, v(4, 0, 18), spine: v(10, 0, 14), left: Toward(0.3f, -0.2f, "flat"), right: Toward(0.3f, -0.2f, "flat")), v(0.15f, -0.13f, 0), "smile", "wink_l")
                    .Touch(1, L, BodyPoint.RightShoulder, 0, 0.05f, -0.1f).Touch(1, R, BodyPoint.LeftShoulder, 0, 0.05f, -0.1f),
                D("twin_paws", "2人で猫の手", "かわいい", "SNS アイコン", "bust",
                    Stand(8, v(0, 0, 11), left: Paw(), right: Paw(0.5f, -0.9f)), v(-0.19f, 0, 8),
                    Stand(-8, v(0, 0, -11), left: Paw(0.5f, -0.9f), right: Paw()), v(0.19f, 0, -8), "cat", "cat"),

                // ---- 仲睦まじい ----
                D("hug_front", "正面からハグ", "仲睦まじい", "ハグ", "waist",
                    Stand(82, v(4, -40, 10), left: Around(-0.15f), right: Around(-0.15f)), v(-0.085f, 0.02f, 82),
                    Stand(-82, v(4, 40, -10), left: Around(-0.4f), right: Around(-0.4f)), v(0.085f, -0.02f, -82), "closed_smile", "closed_smile")
                    .Touch(0, L, BodyPoint.BackUpper, 0.3f, 0, 0).Touch(0, R, BodyPoint.BackUpper, -0.3f, -0.2f, 0)
                    .Touch(1, L, BodyPoint.BackUpper, 0.3f, -0.7f, 0).Touch(1, R, BodyPoint.BackUpper, -0.3f, -0.8f, 0).Look(GazeMode.Pose, GazeMode.Pose),
                D("hug_back", "後ろからハグ", "仲睦まじい", "ハグ 定番", "waist",
                    Stand(0, v(0, 0, 10), left: FrontClasp(), right: FrontClasp()), v(0, 0.06f, 0),
                    Stand(0, v(6, 0, -10), spine: v(8, 0, 4), left: Around(-0.3f), right: Around(-0.35f)), v(0.11f, -0.09f, 0), "shy_smile", "gentle")
                    .Touch(1, L, BodyPoint.Chest, -0.2f, -0.35f, 0.12f).Touch(1, R, BodyPoint.Chest, 0.2f, -0.55f, 0.12f),
                D("hug_side", "横からハグ", "仲睦まじい", "ハグ", "waist",
                    Stand(45, v(0, -40, 12), spine: v(3, 0, 6), left: Around(-0.3f), right: Around(-0.3f)), v(-0.11f, -0.01f, 45),
                    Stand(-4, v(0, 0, -8)), v(0.08f, 0.01f, -4), "closed_smile", "smile")
                    .Touch(0, R, BodyPoint.BackUpper, 0, -0.5f, -0.05f).Touch(0, L, BodyPoint.Chest, 0, -0.45f, 0.15f),
                D("lean_shoulder", "肩にもたれる", "仲睦まじい", "定番 エモい", "waist",
                    Stand(4, v(0, 0, -6), left: FrontClasp(), right: FrontClasp()), v(-0.1f, 0, 4),
                    Stand(-8, v(4, 0, -26), spine: v(0, 0, -11), left: FrontClasp(), right: FrontClasp()), v(0.12f, 0, -8), "gentle", "relieved")
                    .Look(GazeMode.Camera, GazeMode.Pose),
                D("gaze_hands", "手をつないで見つめ合う", "仲睦まじい", "手つなぎ エモい", "thigh",
                    Stand(78, v(0, 0, 6), left: Toward(0.45f, -0.45f), right: Toward(0.45f, -0.45f)), v(-0.19f, 0, 78),
                    Stand(-78, v(0, 0, -6), left: Toward(0.45f, -0.45f), right: Toward(0.45f, -0.45f)), v(0.19f, 0, -78), "gentle", "shy_smile")
                    .Touch(0, R, BodyPoint.MeetLeft).Touch(1, L, BodyPoint.MeetRight).Touch(0, L, BodyPoint.MeetRight).Touch(1, R, BodyPoint.MeetLeft)
                    .Look(GazeMode.Partner, GazeMode.Partner),
                D("fix_hair", "髪を整える", "仲睦まじい", "日常", "bust",
                    Stand(55, v(6, -5, 0), left: Toward(0.5f, 0.2f, "cheek"), right: Toward(0.5f, 0.12f, "cheek")), v(-0.16f, 0, 55),
                    Stand(-20, v(8, 0, 6)), v(0.11f, 0, -20), "gentle", "closed_smile")
                    .Touch(0, R, BodyPoint.RightCheek, 0.1f, 0.15f, -0.15f).Look(GazeMode.Partner, GazeMode.Pose),
                D("forehead_touch", "額を寄せる", "仲睦まじい", "エモい", "face",
                    Stand(88, v(14, 0, 0), spine: v(5, 0, 0), left: FrontClasp(), right: FrontClasp()), v(-0.09f, 0, 88),
                    Stand(-88, v(14, 0, 0), spine: v(5, 0, 0), left: FrontClasp(), right: FrontClasp()), v(0.09f, 0, -88), "closed_smile", "closed_smile")
                    .Look(GazeMode.Pose, GazeMode.Pose),
                D("sit_close", "寄り添って座る", "仲睦まじい", "座り エモい", "full",
                    Sit(0.5f, "sofa", 6, v(0, 0, 10), v(0, 0, 4)), v(-0.1f, 0, 6),
                    Sit(0.5f, null, -6, v(0, 0, -16), v(0, 0, -8)), v(0.1f, 0, -6), "gentle", "relieved").Set("sofa_room"),
                D("cling_arm", "腕にしがみつく", "仲睦まじい", "かわいい", "thigh",
                    Stand(4, v(0, -8, 4), right: Side(-0.8f)), v(-0.11f, 0, 4),
                    Stand(-30, v(0, 10, -16), spine: v(0, 0, -5), left: Around(-0.5f, "hold"), right: Around(-0.4f, "hold")), v(0.11f, 0.01f, -30), "smile", "big_smile")
                    .Touch(1, L, BodyPoint.RightForearm, 0, 0, 0.1f).Touch(1, R, BodyPoint.RightUpperArm, 0.05f, 0, 0.08f),
                D("hand_on_head", "頭に手を添える", "仲睦まじい", "アイコン", "bust",
                    Stand(14, v(0, 0, 6), right: Over(0.3f, "flat")), v(-0.12f, -0.02f, 14),
                    Stand(-6, v(4, 0, -12)), v(0.11f, 0.01f, -6), "gentle", "shy_smile")
                    .Touch(0, R, BodyPoint.HeadTop, 0.35f, -0.25f, -0.1f),

                // ---- 日常 ----
                D("walk_side", "並んで歩く", "日常", "動き 自然体", "full",
                    WalkStep(6, false), v(-0.19f, 0, 6), WalkStep(-6, true), v(0.19f, 0, -6)).Look(GazeMode.Camera, GazeMode.Camera),
                D("run_together", "一緒に走る", "日常", "動き 元気", "full",
                    RunStep(22, false), v(-0.21f, 0.05f, 22), RunStep(22, true), v(0.2f, -0.05f, 22), "big_smile", "big_smile"),
                D("lead_hand", "手を引いて歩く", "日常", "動き エモい", "full",
                    WalkStep(12, false, right: Arm(Anchor.Shoulder, v(0.1f, -0.55f, -0.5f), v(0.4f, 0, -1), v(0, -0.6f, -0.8f), v(-1, 0, 0), "relaxed"), head: v(0, 25, 0)), v(-0.08f, 0.2f, 12),
                    WalkStep(0, true, left: Toward(0.62f, -0.35f)), v(0.12f, -0.2f, 0), "big_smile", "smile")
                    .Touch(1, L, BodyPoint.RightHand),
                D("phone_look", "スマホを一緒に見る", "日常", "自然体", "bust",
                    Stand(16, v(16, 8, 8), left: Rest(), right: Hold(-0.1f, 0.5f)).Prop("phone"), v(-0.095f, 0, 16),
                    Stand(-22, v(16, -12, -12), spine: v(6, 0, -4)), v(0.11f, -0.01f, -22), "smile", "smile")
                    .Look(GazeMode.Pose, GazeMode.Pose).Note("A が端末を持ちます"),
                D("selfie_two", "2人で自撮り", "日常", "SNS 定番", "upper",
                    Stand(4, v(0, 0, 14), left: PeaceFace(), right: Arm(Anchor.Shoulder, v(0.1f, 0.12f, 0.72f), v(0.8f, -0.8f, 0), v(-0.15f, 0.8f, 0.55f), v(-0.35f, -0.1f, -0.93f), "phone")).Prop("phone"), v(-0.105f, 0.05f, 4),
                    Stand(-4, v(0, 0, -14), spine: v(0, 0, -5), right: PeaceFace()), v(0.105f, -0.05f, -4), "wink_l", "big_smile").Cam(0, -8),
                D("take_photo", "写真を撮る", "日常", "自然体", "waist",
                    Stand(52, v(4, -10, 0),
                        left: Arm(Anchor.Chin, v(0.46f, -0.72f, 0.95f), v(0.6f, -1, 0), v(-0.35f, 0.9f, 0.15f), v(-1, 0, 0), "hold"),
                        right: Arm(Anchor.Chin, v(0.46f, -0.72f, 0.95f), v(0.6f, -1, 0), v(-0.35f, 0.9f, 0.15f), v(-1, 0, 0), "hold")).Prop("camera", 2), v(-0.29f, 0.08f, 52),
                    Stand(-28, v(0, -8, 8), left: PeaceFace()), v(0.2f, -0.04f, -28), "wink_l", "big_smile")
                    .Look(GazeMode.Partner, GazeMode.Partner),
                D("give_bouquet", "花束を渡す", "日常", "贈り物 季節", "thigh",
                    Stand(70, v(0, -12, 0), spine: v(6, 0, 0), left: Hold(-0.35f, 0.55f), right: Hold(-0.45f, 0.55f)).Prop("bouquet", 2), v(-0.2f, 0, 70),
                    Stand(-60, v(6, 14, 8), left: Hold(-0.3f, 0.5f), right: Hold(-0.4f, 0.5f)), v(0.2f, 0, -60), "shy_smile", "surprised")
                    .Look(GazeMode.Partner, GazeMode.Partner),
                D("give_gift", "プレゼントを渡す", "日常", "贈り物", "thigh",
                    Stand(66, v(-4, -20, 8), spine: v(10, 0, 0), left: Hold(-0.25f, 0.62f), right: Hold(-0.25f, 0.62f)).Prop("gift", 2), v(-0.22f, 0, 66),
                    Stand(-66, v(8, 20, 0), left: Hold(-0.3f, 0.55f), right: Hold(-0.3f, 0.55f)), v(0.22f, 0, -66), "shy_smile", "big_smile")
                    .Look(GazeMode.Partner, GazeMode.Partner),
                D("share_umbrella", "傘を共有", "日常", "季節 エモい", "full",
                    Stand(8, v(0, 0, 8), right: Arm(Anchor.Chest, v(0.02f, -0.02f, 0.34f), v(0.8f, -1, -0.2f), v(-0.6f, 0.35f, 0.7f), v(-0.8f, 0, -0.6f), "fist")).Prop("umbrella"), v(-0.095f, 0, 8),
                    Stand(-10, v(0, 6, -10), left: FrontClasp(), right: FrontClasp()), v(0.095f, -0.02f, -10), "gentle", "smile"),
                D("cheers", "乾杯", "日常", "元気 季節", "waist",
                    Stand(32, v(0, -18, 0), right: Arm(Anchor.Chin, v(-0.05f, -0.75f, 1.2f), v(0.7f, -1, 0), v(-0.8f, 0.3f, 0.5f), v(-0.6f, 0.2f, -0.77f), "hold")).Prop("drink"), v(-0.2f, 0, 32),
                    Stand(-32, v(0, 18, 0), left: Arm(Anchor.Chin, v(-0.05f, -0.75f, 1.2f), v(0.7f, -1, 0), v(-0.8f, 0.3f, 0.5f), v(-0.6f, 0.2f, -0.77f), "hold")).Prop("drink", 0), v(0.2f, 0, -32), "big_smile", "big_smile")
                    .Touch(0, R, BodyPoint.MeetLeft, -0.12f, 0, 0).Touch(1, L, BodyPoint.MeetRight, 0.12f, 0, 0),

                // ---- 座り ----
                D("sofa_two", "ソファに座る", "座り", "日常", "full",
                    Sit(0.46f, "sofa", 8, v(0, 0, -6)), v(-0.19f, 0, 8),
                    Sit(0.46f, null, -8, v(0, 0, 6)), v(0.19f, 0, -8), "gentle", "smile").Set("sofa_room"),
                D("bench_two", "ベンチに座る", "座り", "日常 季節", "full",
                    Sit(0.52f, "stool", 4, v(0, -14, 0)), v(-0.2f, 0, 4),
                    Sit(0.52f, "stool", -4, v(0, 14, 0)), v(0.2f, 0, -4)).Set("sakura"),
                D("floor_row", "床に並んで座る", "座り", "日常 かわいい", "full",
                    Sit(0.02f, null, 16, v(0, 0, 8), v(-8, 0, 0), Side(-0.95f, "flat"), Side(-0.95f, "flat")), v(-0.23f, 0, 16),
                    Sit(0.02f, null, -16, v(0, 0, -8), v(-8, 0, 0), Side(-0.95f, "flat"), Side(-0.95f, "flat")), v(0.23f, 0, -16)).Cam(0, 12),
                D("sit_back", "背中合わせに座る", "座り", "エモい", "full",
                    Sit(0.02f, null, -90, v(-6, 55, 0)), v(-0.11f, 0, -90),
                    Sit(0.02f, null, 90, v(-6, -55, 0)), v(0.11f, 0, 90), "serene", "smile").Cam(0, 8),
                D("sit_shoulder", "肩を寄せて座る", "座り", "エモい 仲睦まじい", "full",
                    Sit(0.02f, null, 6, v(0, 0, 14), v(0, 0, 6)), v(-0.1f, 0, 6),
                    Sit(0.02f, null, -6, v(0, 0, -18), v(0, 0, -10)), v(0.1f, 0, -6), "gentle", "relieved").Cam(0, 6),
                D("sit_facing", "向かい合って座る", "座り", "日常", "full",
                    Sit(0.5f, "chair", 68, v(0, -35, 0)), v(-0.32f, 0, 68),
                    Sit(0.5f, "chair", -68, v(0, 35, 0)), v(0.32f, 0, -68), "smile", "big_smile")
                    .Look(GazeMode.Partner, GazeMode.Partner),
                D("lap_pillow", "膝枕", "座り", "仲睦まじい", "full",
                    LapSit(), v(-0.14f, -0.05f, 0),
                    LieDown(), v(0.22f, 0.13f, 90), "gentle", "closed_smile")
                    .Touch(0, R, BodyPoint.HeadTop, 0, -0.2f, 0).Look(GazeMode.Partner, GazeMode.Pose).Cam(-32, 24),
                D("across_table", "テーブル越し", "座り", "日常", "waist",
                    Sit(0.55f, "table", 70, v(0, -40, 6), v(12, 0, 0)), v(-0.4f, 0, 70),
                    Sit(0.55f, "table", -70, v(0, 40, -6), v(12, 0, 0)), v(0.4f, 0, -70), "smile", "gentle").Set("cafe"),

                // ---- その他 ----
                D("princess_carry", "お姫様抱っこ", "その他", "特別", "full",
                    Stand(0, v(10, 14, 0), spine: v(-6, 0, 0), left: Around(-0.55f, "hold"), right: Around(-0.55f, "hold")), v(0, -0.06f, 0),
                    Carried(), v(0.02f, 0.09f, -90), "big_smile", "shy_smile")
                    .Raise(0, 0.13f).Touch(0, R, BodyPoint.BackUpper, 0, -0.35f, 0).Touch(0, L, BodyPoint.Knees, 0, -0.15f, 0).Note("体格が近いか A が大きいと自然です"),
                D("piggyback", "おんぶ", "その他", "特別 元気", "full",
                    Stand(0, v(-4, 0, 0), spine: v(14, 0, 0), left: Behind(), right: Behind()), v(0, 0.02f, 0),
                    Riding(), v(0, -0.13f, 0), "smile", "big_smile")
                    .Raise(0, 0.2f).Touch(0, L, BodyPoint.Knees, -0.5f, -0.1f, 0).Touch(0, R, BodyPoint.Knees, 0.5f, -0.1f, 0)
                    .Touch(1, L, BodyPoint.Chest, -0.3f, 0.1f, 0.1f).Touch(1, R, BodyPoint.Chest, 0.3f, 0.1f, 0.1f),
                D("dance", "ダンス", "その他", "動き 特別", "full",
                    Stand(68, v(0, -20, 6), left: Side(-0.35f), right: Around(-0.45f)), v(-0.14f, 0, 68),
                    Stand(-68, v(0, 20, -6), left: Over(0.1f), right: Side(-0.35f)), v(0.14f, 0, -68), "gentle", "closed_smile")
                    .Touch(0, L, BodyPoint.MeetRight).Touch(1, R, BodyPoint.MeetLeft).Touch(0, R, BodyPoint.BackUpper, 0, -0.9f, 0)
                    .Touch(1, L, BodyPoint.RightShoulder, 0, 0, 0).Look(GazeMode.Partner, GazeMode.Partner),
                D("jump_together", "一緒にジャンプ", "その他", "動き 元気", "full",
                    JumpPose(false), v(-0.23f, 0, 6), JumpPose(true), v(0.23f, 0, -6), "big_smile", "big_smile"),
                D("height_compare", "身長比べ", "その他", "日常 かわいい", "full",
                    Stand(0, v(0, 0, 0), right: Arm(Anchor.Head, v(-0.5f, 0.75f, 0.15f), v(1, -0.5f, 0), v(-1, 0, 0), v(0, -1, 0), "flat")), v(-0.13f, 0, 0),
                    Stand(0, v(-4, 0, 0)), v(0.13f, 0, 0), "smug", "puff")
                    .Touch(0, R, BodyPoint.HeadTop, 0, 0.08f, 0).Note("身長差があるほど面白くなります"),
                D("crouch_match", "しゃがんで身長を合わせる", "その他", "身長差 仲睦まじい", "thigh",
                    Stand(14, v(0, 0, 12), spine: v(8, 0, 4), left: PeaceFace()), v(-0.11f, 0, 14),
                    Stand(-10, v(0, 0, -10), right: PeaceFace()), v(0.11f, -0.02f, -10), "gentle", "big_smile")
                    .Crouch(0.16f, 0).Note("高い方を A にします。身長差に合わせて腰の高さを調整します"),
            };
        }

        static PoseDef WalkStep(float yaw, bool flip, ArmSpec left = null, ArmSpec right = null, Vector3 head = default)
        {
            var forward = Arm(Anchor.Shoulder, v(0.14f, -0.88f, 0.32f), v(0.5f, -0.2f, -1), v(0, -0.9f, 0.4f), v(-1, 0, 0), "relaxed");
            var back = Arm(Anchor.Shoulder, v(0.18f, -0.9f, -0.26f), v(0.5f, -0.2f, -1), v(0, -0.95f, -0.3f), v(-1, 0, 0), "relaxed");
            var p = Stand(yaw, head, left: left ?? (flip ? back : forward), right: right ?? (flip ? forward : back));
            var front = Leg(0, 0.03f, 0.24f).Turn(5, -8);
            var rear = Leg(0, 0.07f, -0.2f).Turn(5, 28);
            p.Legs(flip ? rear : front, flip ? front : rear);
            return p;
        }

        static PoseDef RunStep(float yaw, bool flip)
        {
            var forward = Arm(Anchor.Shoulder, v(0.16f, -0.45f, 0.6f), v(0.4f, -0.6f, -1), v(-0.1f, 0.4f, 0.9f), v(-1, 0, 0), "relaxed");
            var back = Arm(Anchor.Shoulder, v(0.22f, -0.55f, -0.55f), v(0.4f, 0.2f, -1), v(0.1f, -0.5f, -0.85f), v(-1, 0, 0), "relaxed");
            var p = Stand(yaw, v(-6, -16, 0), v(9, 0, 0), flip ? back : forward, flip ? forward : back);
            var front = Leg(0, 0.03f, 0.36f).Turn(3);
            var rear = Leg(0, 0.28f, -0.4f).Turn(3, 50);
            p.Legs(flip ? rear : front, flip ? front : rear);
            return p;
        }

        static PoseDef JumpPose(bool flip)
        {
            var up = Arm(Anchor.Shoulder, v(0.62f, 0.62f, 0.15f), v(0.5f, -0.6f, -0.6f), v(0.55f, 0.83f, 0), v(0, 0, 1), "open");
            var mid = Arm(Anchor.Shoulder, v(0.72f, 0.2f, 0.2f), v(0.5f, -0.6f, -0.6f), v(0.8f, 0.5f, 0), v(0, 0, 1), "peace");
            var p = Stand(0, v(-3, 0, flip ? -9 : 9), left: flip ? mid : up, right: flip ? up : mid);
            p.Legs(Leg(0.08f, flip ? 0.14f : 0.3f, -0.2f).Turn(10, 40), Leg(0.04f, flip ? 0.3f : 0.14f, 0.04f).Turn(10, 35));
            p.lift = 0.26f;
            return p;
        }

        /// <summary>脚を前に伸ばして座る(膝枕をする側)。</summary>
        static PoseDef LapSit()
        {
            var p = Sit(0.02f, null, 0, v(22, 0, 8), v(8, 0, 0), Lap(), Lap());
            p.Legs(Leg(-0.04f, 0.02f, 0.9f).Knee(0, 1, 0.1f), Leg(-0.06f, 0.02f, 0.92f).Knee(0, 1, 0.1f));
            return p;
        }

        /// <summary>あお向けに寝る(膝枕)。腰を大きく後ろへ倒す。</summary>
        static PoseDef LieDown()
        {
            var p = Stand(0, v(10, 0, 0), left: FrontClasp(), right: FrontClasp());
            p.hips = v(-88, 0, 0);
            p.seatHeight = 0.12f;
            p.Legs(Leg(0, 0.02f, 0.82f).Knee(0, 1, 0.1f), Leg(0, 0.05f, 0.76f).Knee(0, 1, 0.1f));
            return p;
        }

        /// <summary>抱き上げられる側。横向きに体を倒し、膝を曲げる。</summary>
        static PoseDef Carried()
        {
            var p = Stand(0, v(14, 26, 8), left: FrontClasp(), right: Over(0.3f));
            p.hips = v(-44, 0, 0);
            p.spine = v(12, 0, 0);
            p.keepFeet = true;
            p.Legs(Leg(0, 0.62f, 0.46f).Knee(0, 1, 0.4f), Leg(0, 0.56f, 0.5f).Knee(0, 1, 0.4f));
            return p;
        }

        /// <summary>おぶわれる側。脚を前へ回す。</summary>
        static PoseDef Riding()
        {
            var p = Stand(0, v(2, 0, -14), spine: v(10, 0, 0), left: Around(0.05f, "relaxed"), right: Around(0.05f, "relaxed"));
            p.keepFeet = true;
            p.Legs(Leg(0.2f, 0.45f, 0.3f).Knee(0.3f, 0, 1).Turn(20, 30), Leg(0.2f, 0.45f, 0.3f).Knee(0.3f, 0, 1).Turn(20, 30));
            return p;
        }

        static List<DuoDef> duos;
        public static List<DuoDef> Duos => duos ?? (duos = BuildDuo());
        static PoseDef DuoPart(string id) => id != null && id.StartsWith("duo_")
            ? Duos.Select(d => d.a.id == id ? d.a : d.b.id == id ? d.b : null).FirstOrDefault(p => p != null) : null;
    }
}

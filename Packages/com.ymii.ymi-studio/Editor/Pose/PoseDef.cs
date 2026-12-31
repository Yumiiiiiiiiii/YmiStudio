using UnityEngine;

namespace Ymi.PhotoStudio
{
    public enum Anchor { Shoulder, Head, Chin, Chest, Waist, Hips, Floor }

    /// <summary>
    /// 腕の指定。ベクトルは x=体の外側, y=上, z=前。左右で自動的に鏡像になる。
    /// Head/Chin のオフセットは頭サイズ単位、それ以外は腕長単位。
    /// </summary>
    public class ArmSpec
    {
        public Anchor anchor = Anchor.Shoulder;
        public Vector3 offset = new Vector3(0.12f, -0.97f, 0.04f);
        public Vector3 elbow = new Vector3(0.6f, -0.2f, -0.7f);
        public Vector3 fingers = new Vector3(0, -1, 0.05f);
        public Vector3 palm = new Vector3(-1, 0, 0);
        public string hand = "relaxed";

        public ArmSpec() { }
        public ArmSpec(Anchor anchor, Vector3 offset, Vector3 elbow, Vector3 fingers, Vector3 palm, string hand)
        { this.anchor = anchor; this.offset = offset; this.elbow = elbow; this.fingers = fingers; this.palm = palm; this.hand = hand; }
    }

    /// <summary>脚の指定。足首位置は初期位置からのずれ(脚長単位)。</summary>
    public class LegSpec
    {
        public Vector3 foot;                               // x=外, y=上, z=前
        public Vector3 knee = new Vector3(0.05f, 0, 1);    // 膝が向く方向
        public float footYaw = 6f;                         // +で外向き
        public float footPitch;                            // +でつま先下げ
        public LegSpec() { }
        public LegSpec(float x, float y, float z) { foot = new Vector3(x, y, z); }
        public LegSpec Knee(float x, float y, float z) { knee = new Vector3(x, y, z); return this; }
        public LegSpec Turn(float yaw, float pitch = 0) { footYaw = yaw; footPitch = pitch; return this; }
    }

    /// <summary>
    /// 角度は度。Vector3(pitch, yaw, roll): pitch+ 前傾/うつむき, yaw+ アバター右向き, roll+ アバター右へ傾く。
    /// </summary>
    public class PoseDef
    {
        public string id, name, category;
        public string[] tags = new string[0];
        public string expression = "smile";
        public string framing = "bust";
        public string prop;                                // 推奨小物
        public int propHand = 1;                           // 0=左 1=右 2=両手の中間
        public float bodyYaw;                              // 体全体の向き
        public Vector3 hips;                               // 腰の角度
        public Vector3 hipsOffset;                         // 脚長単位
        public Vector3 spine, chest, neck, head;
        public float shoulderLiftL, shoulderLiftR;
        public float seatHeight = -1f;                     // 0以上なら座りポーズ(脚長比)
        public float lift;                                 // 浮かせる高さ(脚長比)
        public bool keepFeet;                              // trueなら接地補正をしない
        public ArmSpec left = new ArmSpec(), right = new ArmSpec();
        public LegSpec legL = new LegSpec(0, 0, 0), legR = new LegSpec(0, 0, 0);
    }
}

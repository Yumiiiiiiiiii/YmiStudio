using System.Collections.Generic;
using System.Linq;

namespace Ymi.PhotoStudio
{
    /// <summary>意味スロット → BlendShape名の候補(優先順)。</summary>
    public static class ExpressionSlots
    {
        static readonly Dictionary<string, string[]> Map = new Dictionary<string, string[]>
        {
            // 目・まぶた
            { "blink", new[] { "eye_blink", "まばたき", "blink", "Eye_Closed", "vrc.blink" } },
            { "blinkL", new[] { "eye_blink_left", "eye_blink.L", "ウィンク", "wink_L" } },
            { "blinkR", new[] { "eye_blink_right", "eye_blink.R", "ウィンク右", "wink_R" } },
            { "smileEye", new[] { "eye_smile", "eye_happy", "笑い" } },
            { "smileEyeL", new[] { "eye_smile_left", "eye_happy.L", "ウィンク" } },
            { "smileEyeR", new[] { "eye_smile_right", "eye_happy.R", "ウィンク右" } },
            { "gentleEye", new[] { "eye_nagomi", "eye_relaxed", "なごみ" } },
            { "halfEye", new[] { "eye_half_closed", "eye_relaxed_2", "eye_straight" } },
            { "jitoEye", new[] { "eye_zito", "eye_straight_2", "じと目", "eye_straight" } },
            { "surpriseEye", new[] { "eye_surprise", "eye_surprised", "びっくり", "Eye_Wide" } },
            { "sadEye", new[] { "eye_tare", "eye_sad", "lower_eyelid_tare" } },
            { "angryEye", new[] { "eye_turi", "eye_angry", "eye_turi_02" } },
            { "angryEyeSharp", new[] { "eye_angry_2", "eye_turi_03", "eye_turi", "eye_angry" } },
            { "sadEyeDeep", new[] { "eye_sad_2", "eye_tare_04", "eye_tare", "eye_sad" } },
            { "tightEye", new[] { "eye_><", "eye_comical_><", "はぅ" } },
            { "pleasureEye", new[] { "eye_pleasure", "eye_preasure" } },
            { "lowerUp", new[] { "lower_eyelid_inner_up", "underlid_up", "Cheek_Squint" } },
            // 瞳
            { "pupilSmall", new[] { "eyeball_small", "pupil_small", "瞳小" } },
            { "pupilBig", new[] { "eyeball_big", "pupil_big", "瞳大" } },
            { "teary", new[] { "eyeball_uruuru", "highlight_tear", "expression_tear", "eye_tears_01" } },
            { "sparkle", new[] { "eye_kirakira", "expression_kira", "星目", "highlight_big" } },
            { "heartEye", new[] { "eye_heart", "expression_heart", "はぁと" } },
            // 眉
            { "browSmile", new[] { "eyebrow_smile", "brow_happy", "にこり" } },
            { "browGentle", new[] { "eyebrow_gentle", "brow_relaxed", "にこり" } },
            { "browSad", new[] { "eyebrow_sad", "brow_sad" } },
            { "browTrouble", new[] { "eyebrow_trouble", "brow_sad_2", "困る" } },
            { "browAngry", new[] { "eyebrow_angry", "brow_angry", "怒り" } },
            { "browSerious", new[] { "eyebrow_serious", "brow_straight", "真面目" } },
            { "browSurprise", new[] { "eyebrow_surprise", "brow_surprised", "上" } },
            { "browUp", new[] { "eyebrow_position_up", "brow_up" } },
            { "browDown", new[] { "eyebrow_position_down", "brow_down" } },
            // 口
            { "mouthSmile", new[] { "mouth_smile", "mouth_happy", "にっこり", "Mouth_Smile", "口角上げ" } },
            { "mouthSmile2", new[] { "mouth_smile_02", "mouth_happy_2", "口角上げ" } },
            { "mouthOpenSmile", new[] { "mouth_wa", "mouth_happy_4", "ワ" } },
            { "mouthA", new[] { "mouth_a", "あ", "vrc.v_aa" } },
            { "mouthI", new[] { "mouth_i", "い" } },
            { "mouthU", new[] { "mouth_u", "う" } },
            { "mouthE", new[] { "mouth_e", "え" } },
            { "mouthO", new[] { "mouth_o", "お" } },
            { "mouthOBig", new[] { "mouth_o_big", "mouth_surprised", "mouth_o" } },
            { "mouthN", new[] { "mouth_n", "mouth_neutral", "ん" } },
            { "mouthTri", new[] { "mouth_△", "∧" } },
            { "mouthCat", new[] { "mouth_ω", "ω" } },
            { "mouthPout", new[] { "mouth_puku", "mouth_relaxed_2", "mouth_sad_5", "Lip_Pucker" } },
            { "cheekPuff", new[] { "mouth_cheek_puku", "face_cheek_inflate", "Cheek_Puff" } },
            { "cheekPuffL", new[] { "mouth_cheek_puku_left", "face_cheek_inflate.L" } },
            { "mouthFrown", new[] { "mouth_bad", "mouth_sad", "口角下げ", "Mouth_Frown" } },
            { "mouthAngry", new[] { "mouth_angry_2", "mouth_i", "mouth_gizagiza", "mouth_angry_1", "mouth_bad" } },
            { "sadTear", new[] { "eye_tears_01" } },
            { "mouthTrouble", new[] { "mouth_sad_6", "mouth_awa_awa_02", "mouth_△", "∧" } },
            { "mouthGrin", new[] { "mouth_v_01", "mouth_grin", "mouth_happy_v" } },
            { "mouthSmirk", new[] { "mouth_smile_left", "mouth_niya.L" } },
            { "mouthSmall", new[] { "mouth_small", "mouth_narrow" } },
            { "mouthWide", new[] { "mouth_wide", "mouth_big" } },
            { "tongue", new[] { "mouth_pero", "tongue_pero", "ぺろっ" } },
            // 頬・特殊
            { "blush", new[] { "Ex_Cheek", "expression_cheek", "照れ", "頬染め", "cheek_blush" } },
            { "blush2", new[] { "Ex_Cheek_2", "expression_hot" } },
            { "tears", new[] { "eye_tears_02", "expression_tear_2", "涙" } },
            { "sweat", new[] { "expression_sweat" } },
            { "dark", new[] { "Ex_Dark", "expression_dark", "青ざめ" } },
        };

        /// <summary>まぶたを閉じる方向に働くスロット。合計を100%に抑える。</summary>
        public static readonly string[] LidClosing = { "blink", "smileEye", "gentleEye", "halfEye", "jitoEye", "tightEye", "pleasureEye" };

        public static IEnumerable<string> All => Map.Keys;

        public static string Resolve(string slot, ICollection<string> shapes) =>
            Map.TryGetValue(slot, out var names) ? names.FirstOrDefault(shapes.Contains) : null;

        /// <summary>同じ役割でも形の大きさが違うシェイプは、重みを弱めて使う。</summary>
        public static float Scale(string slot, string shape) =>
            slot == "mouthTrouble" && shape == "mouth_awa_awa_02" ? 0.45f : 1f;

        public static string Category(string shape)
        {
            var s = shape.ToLowerInvariant();
            bool Has(params string[] keys) => keys.Any(s.Contains);
            if (s.StartsWith("vrc.") || s.StartsWith("eye_look") || s.StartsWith("eye_control")) return "トラッキング";
            if (Has("tongue")) return "舌";
            if (Has("tear", "涙")) return "涙";
            if (Has("highlight", "ハイライト", "光")) return "ハイライト";
            if (Has("eyeball", "pupil", "瞳")) return "瞳";
            if (Has("brow", "眉", "困る", "怒り", "にこり", "真面目")) return "眉毛";
            if (Has("eyelid", "eyelash", "lid_", "upperlid", "underlid", "double_line")) return "まぶた";
            if (Has("cheek", "照れ", "頬")) return "頬・赤面";
            if (Has("mouth", "lip_", "jaw_open", "口", "tooth", "teeth", "ω", "ワ", "ぺろ")) return "口";
            if (Has("eye", "blink", "wink", "ウィンク", "まばたき", "笑い", "なごみ", "じと", "びっくり")) return "目";
            if (Has("expression_", "ex_", "dark", "青ざめ")) return "特殊";
            if (Has("face", "jaw", "nose", "ear")) return "顔全体";
            return "その他";
        }
    }
}

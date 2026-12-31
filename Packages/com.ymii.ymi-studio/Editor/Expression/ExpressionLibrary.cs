using System.Collections.Generic;
using System.Linq;

namespace Ymi.PhotoStudio
{
    public class ExpressionDef
    {
        public string id, name;
        public string[] tags;
        public (string slot, float weight)[] slots;
    }

    public static class ExpressionLibrary
    {
        static ExpressionDef E(string id, string name, string tags, string spec) => new ExpressionDef
        {
            id = id, name = name, tags = tags.Split(' '),
            slots = spec.Length == 0 ? new (string, float)[0] : spec.Split(' ').Select(p =>
            {
                var kv = p.Split(':');
                return (kv[0], float.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture));
            }).ToArray()
        };

        public static readonly List<ExpressionDef> All = new List<ExpressionDef>
        {
            E("normal", "通常", "自然体", ""),
            E("smile", "微笑み", "かわいい 自然体 清楚", "mouthSmile:90 browGentle:40 smileEye:10"),
            E("gentle", "優しい笑顔", "かわいい 清楚 透明感", "mouthSmile:100 gentleEye:45 browGentle:80"),
            E("big_smile", "満面の笑み", "かわいい 元気", "mouthOpenSmile:85 browSmile:80 smileEye:25 mouthSmile:30"),
            E("closed_smile", "目を閉じた笑顔", "かわいい", "smileEye:100 mouthOpenSmile:60 mouthSmile:40 browSmile:70"),
            E("shy_smile", "照れ笑い", "かわいい", "mouthSmile:70 gentleEye:40 browTrouble:35 blush:100"),
            E("blush", "赤面", "かわいい エモい", "blush:100 mouthN:40 browTrouble:45 teary:25"),
            E("embarrassed", "恥ずかしい", "かわいい", "tightEye:100 blush:100 mouthTri:60 browTrouble:80"),
            E("wink_r", "ウインク右", "かわいい 元気", "blinkR:100 mouthOpenSmile:60 mouthSmile:40 browSmile:60"),
            E("wink_l", "ウインク左", "かわいい 元気", "blinkL:100 mouthOpenSmile:60 mouthSmile:40 browSmile:60"),
            E("mischief", "いたずら顔", "かわいい かっこいい", "blinkL:100 tongue:100 mouthSmile:50 browSmile:50"),
            E("smug", "ドヤ顔", "かっこいい", "jitoEye:35 mouthSmirk:100 browSerious:60 mouthSmile:30"),
            E("sleepy", "眠そう", "日常 エモい", "blink:68 browTrouble:25 mouthO:30"),
            E("yawn", "あくび", "日常", "blink:100 mouthOBig:85 browTrouble:50 tears:35"),
            E("troubled", "困り顔", "日常", "browTrouble:100 mouthTrouble:100 sadEye:40 sweat:100"),
            E("sad", "悲しい", "エモい ダーク", "browSad:100 sadEyeDeep:100 mouthFrown:100 blink:40 sadTear:100"),
            E("crying", "泣き顔", "エモい", "tightEye:100 tears:100 browSad:100 mouthOBig:40 blush:50"),
            E("teary", "涙目", "エモい 透明感", "teary:100 tears:60 browSad:70 mouthTri:30 blush:40"),
            E("surprised", "驚き", "元気", "surpriseEye:90 pupilSmall:45 browSurprise:100 mouthOBig:55"),
            E("angry", "怒り", "かっこいい ダーク", "browAngry:100 angryEyeSharp:100 mouthAngry:100"),
            E("pouty", "むすっとした顔", "かわいい", "jitoEye:25 browAngry:45 mouthPout:70 mouthFrown:25"),
            E("puff", "頬を膨らませる", "かわいい", "cheekPuff:100 browAngry:50 mouthSmall:60"),
            E("jito", "ジト目", "かっこいい 日常", "jitoEye:100 mouthN:50 browSerious:30"),
            E("cool", "クール", "かっこいい ダーク サイバー", "halfEye:40 browSerious:80 mouthSmile:25"),
            E("expressionless", "無表情", "かっこいい サイバー ダーク", "halfEye:12"),
            E("pucker", "口をすぼめる", "かわいい", "mouthU:70 gentleEye:15 browSurprise:30"),
            E("cat", "猫っぽい表情", "かわいい", "mouthCat:100 gentleEye:20 browSmile:50 blush:50"),
            E("sparkle", "キラキラした目", "かわいい 幻想的 元気", "sparkle:100 pupilBig:30 mouthOpenSmile:65 browSurprise:50"),
            E("question", "疑問顔", "日常", "browSurprise:70 mouthTri:45 pupilSmall:20"),
            E("relieved", "安心した表情", "自然体 清楚", "blink:100 mouthSmile:90 browGentle:80"),
            E("serene", "穏やかな伏し目", "清楚 透明感 エモい", "halfEye:65 browGentle:50 mouthSmile:60"),
            E("heart", "ときめき", "かわいい", "heartEye:100 blush:100 mouthOpenSmile:50 browSmile:60"),
            E("tehe", "てへぺろ", "かわいい 元気", "tightEye:100 tongue:100 mouthSmile:60 blush:60"),
        };

        public static ExpressionDef Get(string id) => All.FirstOrDefault(e => e.id == id) ?? All[0];
    }
}

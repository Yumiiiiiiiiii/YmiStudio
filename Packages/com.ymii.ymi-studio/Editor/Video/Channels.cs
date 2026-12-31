using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>キーフレームで扱える項目。UIの◆、Auto Key、収録が同じ表を使う。</summary>
    public sealed class Channel
    {
        public string name, label, group;
        public bool discrete;       // true: 補間しない(ON/OFF、文字列)
        public bool text;
        public bool angle;
        public float min = float.MinValue, max = float.MaxValue;
        public Func<ShotState, int, float[]> get;
        public Action<ShotState, int, float[]> set;
        public Func<ShotState, int, string> getText;
        public Action<ShotState, int, string> setText;
    }

    public static class Channels
    {
        static float[] F(float a) => new[] { a };
        static float[] V(Vector3 v) => new[] { v.x, v.y, v.z };
        static float[] C(Color c) => new[] { c.r, c.g, c.b };
        static Vector3 V(float[] v) => new Vector3(v[0], v[1], v[2]);
        static Color C(float[] v) => new Color(v[0], v[1], v[2], 1);

        static Channel Float(string group, string name, string label, Func<ShotState, int, float> get, Action<ShotState, int, float> set,
            float min = float.MinValue, float max = float.MaxValue, bool angle = false, bool discrete = false) =>
            new Channel
            {
                group = group, name = name, label = label, min = min, max = max, angle = angle, discrete = discrete,
                get = (s, a) => F(get(s, a)), set = (s, a, v) => set(s, a, Mathf.Clamp(v[0], min, max)),
            };

        static Channel Vector(string group, string name, string label, Func<ShotState, int, Vector3> get, Action<ShotState, int, Vector3> set) =>
            new Channel { group = group, name = name, label = label, get = (s, a) => V(get(s, a)), set = (s, a, v) => set(s, a, V(v)) };

        static Channel Colour(string group, string name, string label, Func<ShotState, Color> get, Action<ShotState, Color> set) =>
            new Channel { group = group, name = name, label = label, get = (s, a) => C(get(s)), set = (s, a, v) => set(s, C(v)) };

        static Channel Text(string group, string name, string label, Func<ShotState, int, string> get, Action<ShotState, int, string> set) =>
            new Channel { group = group, name = name, label = label, text = true, discrete = true, getText = get, setText = set };

        static List<Channel> Build()
        {
            var list = new List<Channel>();
            ActorState A(ShotState s, int i) => s.actors[Mathf.Clamp(i, 0, s.actors.Count - 1)];

            list.Add(Vector("actor", "position", "位置", (s, a) => A(s, a).position, (s, a, v) => A(s, a).position = v));
            list.Add(Float("actor", "yaw", "向き", (s, a) => A(s, a).yaw, (s, a, v) => A(s, a).yaw = v, angle: true));
            list.Add(Float("actor", "scale", "大きさ", (s, a) => A(s, a).scale, (s, a, v) => A(s, a).scale = v, 0.2f, 3f));
            list.Add(Float("actor", "crouch", "腰の落とし", (s, a) => A(s, a).crouch, (s, a, v) => A(s, a).crouch = v, 0, 0.6f));
            list.Add(Float("actor", "headYaw", "顔の左右", (s, a) => A(s, a).headYaw, (s, a, v) => A(s, a).headYaw = v, -80, 80, true));
            list.Add(Float("actor", "headPitch", "顔の上下", (s, a) => A(s, a).headPitch, (s, a, v) => A(s, a).headPitch = v, -50, 50, true));
            list.Add(Float("actor", "headRoll", "首のかしげ", (s, a) => A(s, a).headRoll, (s, a, v) => A(s, a).headRoll = v, -40, 40, true));
            list.Add(Float("actor", "eyeYaw", "目の左右", (s, a) => A(s, a).eyeYaw, (s, a, v) => A(s, a).eyeYaw = v, -30, 30, true));
            list.Add(Float("actor", "eyePitch", "目の上下", (s, a) => A(s, a).eyePitch, (s, a, v) => A(s, a).eyePitch = v, -20, 20, true));
            list.Add(Float("actor", "headToCamera", "顔をカメラへ", (s, a) => A(s, a).headToCamera, (s, a, v) => A(s, a).headToCamera = v, 0, 1));
            list.Add(Float("actor", "eyesToCamera", "視線をカメラへ", (s, a) => A(s, a).eyesToCamera, (s, a, v) => A(s, a).eyesToCamera = v, 0, 1));
            list.Add(Float("actor", "expressionWeight", "表情の強さ", (s, a) => A(s, a).expressionWeight, (s, a, v) => A(s, a).expressionWeight = v, 0, 1));
            list.Add(Vector("actor", "handLeftOffset", "左手の位置調整", (s, a) => A(s, a).handLeftOffset, (s, a, v) => A(s, a).handLeftOffset = v));
            list.Add(Vector("actor", "handRightOffset", "右手の位置調整", (s, a) => A(s, a).handRightOffset, (s, a, v) => A(s, a).handRightOffset = v));
            list.Add(Vector("actor", "footLeftOffset", "左足の位置調整", (s, a) => A(s, a).footLeftOffset, (s, a, v) => A(s, a).footLeftOffset = v));
            list.Add(Vector("actor", "footRightOffset", "右足の位置調整", (s, a) => A(s, a).footRightOffset, (s, a, v) => A(s, a).footRightOffset = v));
            list.Add(Text("actor", "expression", "表情", (s, a) => A(s, a).expressionId, (s, a, v) => { if (v.Length > 0) A(s, a).expressionId = v; }));
            list.Add(Text("actor", "handLeft", "左手の形", (s, a) => A(s, a).handLeft, (s, a, v) => A(s, a).handLeft = v));
            list.Add(Text("actor", "handRight", "右手の形", (s, a) => A(s, a).handRight, (s, a, v) => A(s, a).handRight = v));
            list.Add(Text("actor", "gaze", "視線の向け先", (s, a) => A(s, a).gaze.ToString(), (s, a, v) => { if (Enum.TryParse(v, out GazeMode g)) A(s, a).gaze = g; }));
            list.Add(Float("actor", "physicsGravity", "揺れ物の重力", (s, a) => A(s, a).physics.gravityScale, (s, a, v) => A(s, a).physics.gravityScale = v, -2, 3));
            list.Add(Float("actor", "physicsDamping", "揺れ物の減衰", (s, a) => A(s, a).physics.damping, (s, a, v) => A(s, a).physics.damping = v, 0.1f, 1.9f));
            list.Add(Float("actor", "physicsOn", "揺れ物を動かす", (s, a) => A(s, a).physics.enabled ? 1 : 0, (s, a, v) => A(s, a).physics.enabled = v > 0.5f, 0, 1, discrete: true));

            CameraState Cam(ShotState s) => s.camera;
            list.Add(Vector("camera", "position", "カメラ位置", (s, a) => Cam(s).position, (s, a, v) => Cam(s).position = v));
            list.Add(Float("camera", "pitch", "カメラ上下", (s, a) => Cam(s).euler.x, (s, a, v) => Cam(s).euler.x = v, angle: true));
            list.Add(Float("camera", "yaw", "カメラ左右", (s, a) => Cam(s).euler.y, (s, a, v) => Cam(s).euler.y = v, angle: true));
            list.Add(Float("camera", "roll", "カメラロール", (s, a) => Cam(s).euler.z, (s, a, v) => Cam(s).euler.z = v, angle: true));
            list.Add(Float("camera", "focal", "焦点距離", (s, a) => Cam(s).focalLength, (s, a, v) => Cam(s).focalLength = v, 8, 300));
            list.Add(Float("camera", "dof", "ボケ量", (s, a) => s.post.dof, (s, a, v) => s.post.dof = v, 0, 1));
            list.Add(Float("camera", "focusOffset", "ピント位置", (s, a) => s.post.focusOffset, (s, a, v) => s.post.focusOffset = v, -3, 3));

            void Light(string key, string label, Func<LightingState, LightState> light)
            {
                list.Add(Float("light", key + ".intensity", label + "の強さ", (s, a) => light(s.lighting).intensity, (s, a, v) => light(s.lighting).intensity = v, 0, 8));
                list.Add(Float("light", key + ".yaw", label + "の向き", (s, a) => light(s.lighting).yaw, (s, a, v) => light(s.lighting).yaw = v, angle: true));
                list.Add(Float("light", key + ".pitch", label + "の高さ", (s, a) => light(s.lighting).pitch, (s, a, v) => light(s.lighting).pitch = v, -90, 90, true));
                list.Add(Colour("light", key + ".color", label + "の色", s => light(s.lighting).color, (s, c) => light(s.lighting).color = c));
            }
            Light("key", "主光", l => l.key);
            Light("rim", "リム光", l => l.rim);
            Light("back", "逆光", l => l.back);
            list.Add(Float("light", "shadowStrength", "影の濃さ", (s, a) => s.shadow.strength, (s, a, v) => s.shadow.strength = v, 0, 1));

            list.Add(Float("env", "brightness", "背景の明るさ", (s, a) => s.background.brightness, (s, a, v) => s.background.brightness = v, 0, 3));
            list.Add(Float("env", "backgroundYaw", "背景の回転", (s, a) => s.background.yaw, (s, a, v) => s.background.yaw = v, angle: true));
            list.Add(Colour("env", "color1", "背景色1", s => s.background.color1, (s, c) => { s.background.color1 = c; s.background.overrideColors = true; }));
            list.Add(Colour("env", "color2", "背景色2", s => s.background.color2, (s, c) => { s.background.color2 = c; s.background.overrideColors = true; }));
            list.Add(Float("env", "windStrength", "風の強さ", (s, a) => s.wind.sources.Count > 0 ? s.wind.sources[0].strength : 0,
                (s, a, v) => Wind0(s).strength = v, 0, 3));
            list.Add(Float("env", "windYaw", "風向き", (s, a) => s.wind.sources.Count > 0 ? s.wind.sources[0].yaw : 0, (s, a, v) => Wind0(s).yaw = v, angle: true));
            list.Add(Float("env", "gust", "突風", (s, a) => s.wind.gust, (s, a, v) => s.wind.gust = v, 0, 2));
            list.Add(Float("env", "turbulence", "風の乱れ", (s, a) => s.wind.turbulence, (s, a, v) => s.wind.turbulence = v, 0, 2));

            list.Add(Float("post", "exposure", "露出", (s, a) => s.post.exposure, (s, a, v) => s.post.exposure = v, -4, 4));
            list.Add(Float("post", "saturation", "彩度", (s, a) => s.post.saturation, (s, a, v) => s.post.saturation = v, 0, 2));
            list.Add(Float("post", "contrast", "コントラスト", (s, a) => s.post.contrast, (s, a, v) => s.post.contrast = v, 0.3f, 2));
            list.Add(Float("post", "temperature", "色温度", (s, a) => s.post.temperature, (s, a, v) => s.post.temperature = v, -1, 1));
            list.Add(Float("post", "bloom", "ブルーム", (s, a) => s.post.bloom, (s, a, v) => s.post.bloom = v, 0, 2));
            list.Add(Float("post", "vignette", "周辺減光", (s, a) => s.post.vignette, (s, a, v) => s.post.vignette = v, 0, 1));
            list.Add(Float("post", "grain", "フィルム粒子", (s, a) => s.post.grain, (s, a, v) => s.post.grain = v, 0, 1));
            list.Add(Float("post", "softness", "ふんわり", (s, a) => s.post.softness, (s, a, v) => s.post.softness = v, 0, 1));
            foreach (var (id, label) in Effects)
                list.Add(Float("fx", id, label, (s, a) => 0, (s, a, v) => { }, 0, id == "speed" ? 4 : 1));
            return list;
        }

        /// <summary>ShotStateを持たない演出。値は FrameInfo.effects に入る。speed は時間の進み方(1が等速)。</summary>
        public static readonly (string id, string label)[] Effects =
        {
            ("letterbox", "上下の黒帯"), ("fadeBlack", "黒フェード"), ("fadeWhite", "白フェード"), ("flash", "フラッシュ"),
            ("lightLeak", "光漏れ"), ("flare", "レンズフレア"), ("shake", "手ブレ"), ("speed", "時間の速さ"),
            ("sakura", "桜"), ("snow", "雪"), ("rain", "雨"), ("leaves", "木の葉"), ("sparkle", "光の粒"), ("stars", "星"),
            ("bubbles", "シャボン玉"), ("petals", "花びら"), ("orbs", "幻想の光"), ("clouds", "流れる雲"),
        };

        static WindSource Wind0(ShotState s)
        {
            if (s.wind.sources.Count == 0) s.wind.sources.Add(new WindSource { strength = 0, yaw = 90 });
            return s.wind.sources[0];
        }

        static List<Channel> all;
        public static List<Channel> All => all ?? (all = Build());

        /// <summary>target("camera0"/"actor1"/"scene")で使える項目を返す。</summary>
        public static IEnumerable<Channel> For(string target)
        {
            if (target.StartsWith("actor")) return All.Where(c => c.group == "actor");
            if (target.StartsWith("camera")) return All.Where(c => c.group == "camera");
            return All.Where(c => c.group != "actor" && c.group != "camera");
        }

        static readonly Dictionary<string, Channel> cache = new Dictionary<string, Channel>();

        /// <summary>"ex:名前" "shape:レンダラー/キー" "bone:番号" "show:レンダラー" は都度作る。</summary>
        public static Channel Get(string target, string name)
        {
            var key = (target.StartsWith("actor") ? "actor" : target.StartsWith("camera") ? "camera" : "scene") + "|" + name;
            if (cache.TryGetValue(key, out var c)) return c;
            var split = name.IndexOf(':');
            if (split > 0) c = Dynamic(name.Substring(0, split), name.Substring(split + 1), name);
            else c = For(target).FirstOrDefault(x => x.name == name);
            if (c != null) cache[key] = c;
            return c;
        }

        static Channel Dynamic(string kind, string arg, string name)
        {
            ActorState A(ShotState s, int i) => s.actors[Mathf.Clamp(i, 0, s.actors.Count - 1)];
            switch (kind)
            {
                case "ex":
                case "exb":   // Bool / Int は補間しない
                    return Float("actor", name, "EX " + arg,
                        (s, a) => A(s, a).exParams.FirstOrDefault(p => p.name == arg)?.value ?? 0,
                        (s, a, v) =>
                        {
                            var list = A(s, a).exParams;
                            list.RemoveAll(p => p.name == arg);
                            list.Add(new FloatOverride { name = arg, value = v });
                        }, discrete: kind == "exb");
                case "shape":
                {
                    var i = arg.LastIndexOf('/');
                    var renderer = arg.Substring(0, i); var shape = arg.Substring(i + 1);
                    return Float("actor", name, shape,
                        (s, a) => A(s, a).shapes.FirstOrDefault(o => o.renderer == renderer && o.shape == shape)?.value ?? 0,
                        (s, a, v) =>
                        {
                            var list = A(s, a).shapes;
                            list.RemoveAll(o => o.renderer == renderer && o.shape == shape);
                            list.Add(new ShapeOverride { renderer = renderer, shape = shape, value = v });
                        }, 0, 100);
                }
                case "bone":
                {
                    if (!int.TryParse(arg, out var bone)) return null;
                    return Vector("actor", name, ((HumanBodyBones)bone).ToString(),
                        (s, a) => A(s, a).boneOffsets.FirstOrDefault(o => o.bone == bone)?.euler ?? Vector3.zero,
                        (s, a, v) =>
                        {
                            var list = A(s, a).boneOffsets;
                            list.RemoveAll(o => o.bone == bone);
                            list.Add(new BoneOffset { bone = bone, euler = v });
                        });
                }
                case "show":
                    return Float("actor", name, "表示 " + arg,
                        (s, a) => A(s, a).hiddenRenderers.Contains(arg) ? 0 : 1,
                        (s, a, v) =>
                        {
                            var actor = A(s, a);
                            actor.hiddenRenderers.Remove(arg); actor.shownRenderers.Remove(arg);
                            (v > 0.5f ? actor.shownRenderers : actor.hiddenRenderers).Add(arg);
                        }, 0, 1, discrete: true);
                default: return null;
            }
        }
    }
}

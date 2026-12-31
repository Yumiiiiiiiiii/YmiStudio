using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public class PropDef
    {
        public string id, name, hand = "hold";
        public bool furniture;
        public Action<Builder, Transform> build;    // 原点は持ち手。サイズは身長1.35mの想定
    }

    public static class PropLibrary
    {
        static Color H(string s) => Builder.Hex(s);

        public static void Mug(Builder b, Transform p, Vector3 pos, Color color)
        {
            var m = b.Mat(color, 0.7f);
            b.Object("mug", p, b.Cylinder(1.05f), m, pos, new Vector3(0.075f, 0.09f, 0.075f));
            b.Object("drink", p, b.Cylinder(), b.Mat(H("6b4430"), 0.8f), pos + Vector3.up * 0.0435f, new Vector3(0.068f, 0.006f, 0.068f));
            b.Object("handle", p, b.Torus(0.1f), m, pos + new Vector3(0.048f, 0, 0), new Vector3(0.05f, 0.055f, 0.05f));
        }

        public static void Bear(Builder b, Transform p, Vector3 pos, float s, Color fur)
        {
            var m = b.Mat(fur, 0.02f, 10);
            var pale = b.Mat(Color.Lerp(fur, Color.white, 0.55f), 0.02f, 10);
            var dark = b.Mat(H("2a1d18"), 0.6f);
            Vector3 P(float x, float y, float z) => pos + new Vector3(x, y, z) * s;
            b.Ball(p, P(0, 0.13f, 0), new Vector3(0.2f, 0.22f, 0.17f) * s, m);
            b.Ball(p, P(0, 0.31f, 0.01f), new Vector3(0.21f, 0.19f, 0.18f) * s, m);
            b.Ball(p, P(0, 0.29f, 0.09f), new Vector3(0.1f, 0.075f, 0.07f) * s, pale);
            b.Ball(p, P(0, 0.31f, 0.125f), new Vector3(0.033f, 0.025f, 0.02f) * s, dark);
            b.Ball(p, P(0, 0.12f, 0.07f), new Vector3(0.12f, 0.14f, 0.05f) * s, pale);
            for (int side = -1; side <= 1; side += 2)
            {
                b.Ball(p, P(side * 0.08f, 0.4f, 0), new Vector3(0.075f, 0.075f, 0.045f) * s, m);
                b.Ball(p, P(side * 0.08f, 0.4f, 0.02f), new Vector3(0.042f, 0.042f, 0.02f) * s, pale);
                b.Ball(p, P(side * 0.047f, 0.34f, 0.087f), new Vector3(0.02f, 0.024f, 0.012f) * s, dark);
                b.Ball(p, P(side * 0.11f, 0.17f, 0.04f), new Vector3(0.07f, 0.12f, 0.07f) * s, m);
                b.Ball(p, P(side * 0.075f, 0.035f, 0.08f), new Vector3(0.085f, 0.075f, 0.13f) * s, m);
                b.Ball(p, P(side * 0.075f, 0.035f, 0.14f), new Vector3(0.055f, 0.05f, 0.02f) * s, pale);
            }
        }

        public static void Cushion(Builder b, Transform p, Vector3 pos, Color color) =>
            b.Box(p, pos, new Vector3(0.28f, 0.26f, 0.11f), b.Mat(color, 0f, 10), 0.055f, new Vector3(-12, 0, 6));

        /// <summary>origin は床。seat は座面の高さ。</summary>
        public static void Sofa(Builder b, Transform p, Vector3 origin, float width, float seat, Color color)
        {
            var m = b.Mat(color, 0.02f, 10);
            var leg = b.Mat(H("6d4a32"), 0.35f);
            b.Box(p, origin + new Vector3(0, seat - 0.11f, 0), new Vector3(width, 0.22f, 0.55f), m, 0.07f);
            b.Box(p, origin + new Vector3(0, seat + 0.19f, -0.24f), new Vector3(width, 0.42f, 0.17f), m, 0.08f);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(p, origin + new Vector3(s * (width / 2 + 0.06f), seat - 0.02f, 0), new Vector3(0.15f, 0.34f, 0.57f), m, 0.07f);
                for (int z = -1; z <= 1; z += 2)
                    b.Rod(p, origin + new Vector3(s * (width / 2 - 0.05f), 0, z * 0.2f), origin + new Vector3(s * (width / 2 - 0.05f), seat - 0.2f, z * 0.2f), 0.022f, leg);
            }
        }

        static void Chair(Builder b, Transform p, float seat, bool back)
        {
            var wood = b.Mat(H("f2ece4"), 0.45f);
            var pad = b.Mat(H("d99aa6"), 0.05f, 10);
            b.Box(p, new Vector3(0, seat - 0.05f, -0.02f), new Vector3(0.38f, 0.035f, 0.36f), wood);
            b.Box(p, new Vector3(0, seat - 0.022f, -0.02f), new Vector3(0.34f, 0.035f, 0.32f), pad, 0.017f);
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    b.Rod(p, new Vector3(x * 0.18f, 0, z * 0.17f - 0.02f), new Vector3(x * 0.16f, seat - 0.05f, z * 0.14f - 0.02f), 0.018f, wood);
            if (!back) return;
            for (int x = -1; x <= 1; x += 2) b.Rod(p, new Vector3(x * 0.16f, seat - 0.05f, -0.17f), new Vector3(x * 0.16f, seat + 0.38f, -0.2f), 0.018f, wood);
            b.Box(p, new Vector3(0, seat + 0.34f, -0.2f), new Vector3(0.38f, 0.1f, 0.035f), wood, 0.015f);
            b.Box(p, new Vector3(0, seat + 0.18f, -0.19f), new Vector3(0.34f, 0.05f, 0.025f), wood, 0.01f);
        }

        /// <summary>座面の高さを持つ家具。</summary>
        public static bool BuildFurniture(Builder b, Transform p, string id, float seat)
        {
            switch (id)
            {
                case "chair": Chair(b, p, seat, true); return true;
                case "stool": Chair(b, p, seat, false); return true;
                case "sofa": Sofa(b, p, new Vector3(0, 0, -0.08f), 0.95f, seat - 0.02f, H("c98f9d")); return true;
                case "cube": b.Box(p, new Vector3(0, seat / 2 - 0.01f, -0.04f), new Vector3(0.4f, seat - 0.02f, 0.36f), b.Mat(H("f4f4f6"), 0.3f), 0.02f); return true;
                case "table":
                {
                    var wood = b.Mat(H("c49a74"), 0.35f, 1, H("9c7452"));
                    b.Box(p, new Vector3(0, seat, 0.32f), new Vector3(0.8f, 0.035f, 0.42f), wood);
                    for (int x = -1; x <= 1; x += 2)
                        for (int z = -1; z <= 1; z += 2)
                            b.Rod(p, new Vector3(x * 0.36f, 0, 0.32f + z * 0.17f), new Vector3(x * 0.36f, seat, 0.32f + z * 0.17f), 0.022f, wood);
                    return true;
                }
                default: return false;
            }
        }

        static PropDef P(string id, string name, string hand, Action<Builder, Transform> build) =>
            new PropDef { id = id, name = name, hand = hand, build = build };

        public static readonly List<PropDef> All = new List<PropDef>
        {
            P("phone", "スマートフォン", "phone", (b, p) =>
            {
                b.Box(p, Vector3.zero, new Vector3(0.068f, 0.138f, 0.01f), b.Mat(H("f3b9c8"), 0.6f), 0.008f);
                b.Box(p, new Vector3(0, 0, -0.0056f), new Vector3(0.06f, 0.126f, 0.001f), b.Mat(H("101018"), 0.95f), 0.0005f);
                b.Object("lens", p, b.Cylinder(), b.Mat(H("222228"), 0.9f), new Vector3(0.017f, 0.048f, 0.007f), new Vector3(0.018f, 0.004f, 0.018f), new Vector3(90, 0, 0));
            }),
            P("camera", "カメラ", "hold", (b, p) =>
            {
                var body = b.Mat(H("26262a"), 0.35f); var silver = b.Mat(H("c9ccd2"), 0.75f, 0, null, 1, null, 0.8f);
                b.Box(p, Vector3.zero, new Vector3(0.13f, 0.08f, 0.05f), body, 0.01f);
                b.Box(p, new Vector3(0, 0.048f, 0), new Vector3(0.128f, 0.018f, 0.048f), silver, 0.005f);
                b.Object("barrel", p, b.Cylinder(), silver, new Vector3(0, -0.003f, 0.042f), new Vector3(0.062f, 0.036f, 0.062f), new Vector3(90, 0, 0));
                b.Object("glass", p, b.Cylinder(), b.Mat(H("1a2740"), 0.95f), new Vector3(0, -0.003f, 0.061f), new Vector3(0.044f, 0.004f, 0.044f), new Vector3(90, 0, 0));
                b.Box(p, new Vector3(0.042f, 0.063f, 0), new Vector3(0.022f, 0.012f, 0.022f), b.Mat(H("d64550"), 0.6f), 0.004f);
            }),
            P("mug", "マグカップ", "hold", (b, p) => Mug(b, p, Vector3.zero, H("fbd3da"))),
            P("drink", "飲み物", "hold", (b, p) =>
            {
                b.Object("cup", p, b.Cylinder(1.3f), b.Mat(H("f6efe6"), 0.5f), Vector3.zero, new Vector3(0.055f, 0.12f, 0.055f));
                b.Object("sleeve", p, b.Cylinder(1.08f), b.Mat(H("a87b57"), 0.05f, 10), Vector3.zero, new Vector3(0.064f, 0.05f, 0.064f));
                b.Object("lid", p, b.Cylinder(0.85f), b.Mat(H("ffffff"), 0.6f), new Vector3(0, 0.068f, 0), new Vector3(0.076f, 0.018f, 0.076f));
                b.Rod(p, new Vector3(0, 0.06f, 0), new Vector3(0.012f, 0.14f, 0), 0.004f, b.Mat(H("e8698f"), 0.5f));
            }),
            P("bouquet", "花束", "hold", (b, p) =>
            {
                b.Seed(7);
                b.Object("wrap", p, b.Cylinder(2.6f, false), b.Mat(H("fbeee6"), 0.1f, 10), new Vector3(0, 0.02f, 0), new Vector3(0.042f, 0.19f, 0.038f));
                b.Object("tie", p, b.Torus(0.14f), b.Mat(H("e8698f"), 0.5f), new Vector3(0, 0.0f, 0), new Vector3(0.07f, 0.07f, 0.07f), new Vector3(90, 0, 0));
                string[] cs = { "ff8fab", "ffffff", "ffc2d1", "f6d365", "e56b8f" };
                for (int i = 0; i < 16; i++)
                {
                    var pos = b.InBall(new Vector3(0, 0.155f, 0), new Vector3(0.085f, 0.04f, 0.075f));
                    b.Flower(p, new Vector3(pos.x * 0.2f, 0.06f, pos.z * 0.2f), pos.y - 0.05f, 0.07f, H(cs[i % cs.Length]));
                }
                b.Scatter(p, 26, b.Mat(H("6fa565"), 0.1f), _ => b.InBall(new Vector3(0, 0.13f, 0), new Vector3(0.11f, 0.03f, 0.1f)), 0.035f, 0.055f);
            }),
            P("flower", "一輪の花", "finger_heart", (b, p) => { b.Seed(3); b.Flower(p, new Vector3(0, -0.07f, 0), 0.22f, 0.085f, H("ffffff")); }),
            P("plush", "ぬいぐるみ", "hold", (b, p) => Bear(b, p, new Vector3(0, -0.16f, 0), 0.75f, H("c99a6b"))),
            P("umbrella", "傘", "fist", (b, p) =>
            {
                var rod = b.Mat(H("d9d2c4"), 0.6f, 0, null, 1, null, 0.5f);
                b.Rod(p, new Vector3(0, -0.08f, 0), new Vector3(0, 0.62f, 0), 0.008f, rod);
                var canopy = b.Mat(H("f7b7c8"), 0.3f, 0, null, 1, H("f7b7c8").linear * 0.12f);
                b.Object("canopy", p, b.Cylinder(0.05f, false), canopy, new Vector3(0, 0.56f, 0), new Vector3(0.78f, 0.16f, 0.78f));
                b.Ball(p, new Vector3(0, 0.65f, 0), Vector3.one * 0.025f, rod);
                b.Object("hook", p, b.Torus(0.12f), rod, new Vector3(0.025f, -0.1f, 0), Vector3.one * 0.055f);
            }),
            P("book", "本", "hold", (b, p) =>
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    b.Box(p, new Vector3(s * 0.052f, 0, 0), new Vector3(0.104f, 0.15f, 0.006f), b.Mat(H("7b3f4c"), 0.3f), 0.002f, new Vector3(0, -s * 14, 0));
                    b.Box(p, new Vector3(s * 0.05f, 0, -0.008f), new Vector3(0.096f, 0.14f, 0.01f), b.Mat(H("f8f3e8"), 0.05f), 0.002f, new Vector3(0, -s * 14, 0));
                }
            }),
            P("balloon", "風船", "fist", (b, p) =>
            {
                b.Rod(p, Vector3.zero, new Vector3(0.05f, 0.5f, 0), 0.0025f, b.Mat(H("ffffff")));
                b.Object("balloon", p, b.Extrude("heart", 0.32f), b.Mat(H("ff6f91"), 0.85f), new Vector3(0.05f, 0.62f, 0), Vector3.one * 0.26f);
            }),
            P("gift", "プレゼントボックス", "hold", (b, p) =>
            {
                b.Box(p, Vector3.zero, new Vector3(0.14f, 0.11f, 0.1f), b.Mat(H("a9d6ef"), 0.3f), 0.008f);
                var ribbon = b.Mat(H("ffffff"), 0.6f);
                b.Box(p, Vector3.zero, new Vector3(0.022f, 0.113f, 0.103f), ribbon, 0.004f);
                b.Box(p, Vector3.zero, new Vector3(0.143f, 0.022f, 0.103f), ribbon, 0.004f);
                for (int s = -1; s <= 1; s += 2)
                    b.Object("bow", p, b.Torus(0.14f), ribbon, new Vector3(s * 0.025f, 0.068f, 0), new Vector3(0.05f, 0.032f, 0.05f), new Vector3(0, 0, s * 25));
            }),
            P("glasses", "眼鏡", "relaxed", (b, p) =>
            {
                var frame = b.Mat(H("4a3b3b"), 0.7f, 0, null, 1, null, 0.4f);
                for (int s = -1; s <= 1; s += 2)
                {
                    b.Object("rim", p, b.Torus(0.035f), frame, new Vector3(s * 0.038f, 0, 0), new Vector3(0.056f, 0.042f, 0.056f));
                    b.Rod(p, new Vector3(s * 0.067f, 0.004f, 0), new Vector3(s * 0.072f, 0.006f, -0.09f), 0.0016f, frame);
                }
                b.Rod(p, new Vector3(-0.01f, 0.006f, 0), new Vector3(0.01f, 0.006f, 0), 0.0018f, frame);
            }),
            P("cushion", "クッション", "hold", (b, p) => Cushion(b, p, Vector3.zero, H("f2b5c4"))),
            new PropDef { id = "chair", name = "椅子", furniture = true },
            new PropDef { id = "stool", name = "スツール", furniture = true },
            new PropDef { id = "sofa", name = "ソファ", furniture = true },
            new PropDef { id = "cube", name = "撮影用ボックス", furniture = true },
            new PropDef { id = "table", name = "テーブル", furniture = true },
        };

        public static PropDef Get(string id) => All.FirstOrDefault(p => p.id == id);
    }
}

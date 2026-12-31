using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public class BackgroundDef
    {
        public string id, name, category;
        public string[] tags;
        public int mode;
        public Color c1, c2, c3, accent;
        public float amount = 1;
        public Action<Builder, Transform, BackgroundDef> build;
        public bool transparent;
    }

    /// <summary>背景。カメラは+Zから-Zを向き、アバターは原点に立つ。</summary>
    public static class BackgroundLibrary
    {
        static Color H(string s) => Builder.Hex(s);

        static BackgroundDef B(string id, string name, string category, string tags, int mode, string c1, string c2, string c3,
            string accent, float amount, Action<Builder, Transform, BackgroundDef> build) => new BackgroundDef
        {
            id = id, name = name, category = category, tags = tags.Split(' '), mode = mode,
            c1 = H(c1), c2 = H(c2), c3 = H(c3), accent = H(accent), amount = amount, build = build
        };

        // ---- 共通パーツ ----
        /// <summary>照明に左右されず指定色に近く写るよう、一部を自己発光にする。</summary>
        static void Cyc(Builder b, Transform p, Color color, float smooth = 0.05f, float glow = 0.42f) =>
            b.Object("cyclorama", p, b.Cyclorama(), b.Mat(color * (1 - glow * 0.6f), smooth, 0, null, 1, color.linear * glow), Vector3.zero, null, null, false);

        static void Floor(Builder b, Transform p, Material m, float size = 24) =>
            b.Object("floor", p, b.Plane(), m, Vector3.zero, new Vector3(size, 1, size), null, false);

        static void Wall(Builder b, Transform p, float z, Material m, float width = 8, float height = 4) =>
            b.Box(p, new Vector3(0, height / 2, z), new Vector3(width, height, 0.1f), m);

        static void Window(Builder b, Transform p, Vector3 center, Vector2 size, Color sky, float glow)
        {
            var frame = b.Mat(H("f4efe8"), 0.3f);
            b.Box(p, center, new Vector3(size.x, size.y, 0.02f), b.Glow(sky, glow));
            for (int i = -1; i <= 1; i++)
            {
                b.Box(p, center + new Vector3(i * size.x / 2, 0, 0.03f), new Vector3(0.04f, size.y + 0.04f, 0.04f), frame);
                b.Box(p, center + new Vector3(0, i * size.y / 2, 0.03f), new Vector3(size.x + 0.04f, 0.04f, 0.04f), frame);
            }
            b.Box(p, center + new Vector3(0, -size.y / 2 - 0.04f, 0.08f), new Vector3(size.x + 0.14f, 0.04f, 0.16f), frame);
        }

        static void Curtain(Builder b, Transform p, float x, float z, float height, Color color)
        {
            var m = b.Mat(color, 0.05f, 10, null, 1, color.linear * 0.08f);
            for (int i = 0; i < 6; i++)
                b.Object("fold", p, b.Cylinder(), m, new Vector3(x + i * 0.07f - 0.17f, height / 2, z + (i % 2) * 0.03f),
                    new Vector3(0.1f, height, 0.08f));
        }

        static void Plant(Builder b, Transform p, Vector3 pos, float s)
        {
            b.Object("pot", p, b.Cylinder(1.3f), b.Mat(H("c98d6b"), 0.2f), pos + Vector3.up * 0.14f * s, new Vector3(0.22f, 0.28f, 0.22f) * s);
            b.Scatter(p, 90, b.Mat(H("4f8f52"), 0.2f), _ => b.InBall(pos + Vector3.up * 0.55f * s, new Vector3(0.22f, 0.3f, 0.2f) * s), 0.07f * s, 0.14f * s);
        }

        static void Bookshelf(Builder b, Transform p, Vector3 pos, int columns, int rows)
        {
            var wood = b.Mat(H("7a5238"), 0.25f, 1, H("5d3c29"));
            string[] spines = { "8c3b3b", "2f5d62", "c9a227", "4a5a8c", "d9cbb0", "5e7d4a", "73466b" };
            float w = 0.6f, h = 0.34f;
            for (int c = 0; c < columns; c++)
            {
                float x = pos.x + (c - (columns - 1) / 2f) * w;
                for (int r = 0; r < rows; r++)
                {
                    float y = pos.y + r * h;
                    b.Box(p, new Vector3(x, y, pos.z), new Vector3(w, 0.03f, 0.26f), wood);
                    float bx = x - w / 2 + 0.05f;
                    while (bx < x + w / 2 - 0.06f)
                    {
                        float bw = b.R(0.025f, 0.055f), bh = b.R(0.19f, 0.29f);
                        if (b.R(0, 1) > 0.12f)
                            b.Box(p, new Vector3(bx + bw / 2, y + bh / 2 + 0.015f, pos.z), new Vector3(bw * 0.92f, bh, 0.18f),
                                b.Mat(H(spines[(int)b.R(0, spines.Length - 0.01f)]), 0.2f), 0.004f);
                        bx += bw;
                    }
                }
                b.Box(p, new Vector3(x - w / 2, pos.y + rows * h / 2, pos.z), new Vector3(0.04f, rows * h + 0.04f, 0.28f), wood);
                b.Box(p, new Vector3(x + w / 2, pos.y + rows * h / 2, pos.z), new Vector3(0.04f, rows * h + 0.04f, 0.28f), wood);
                b.Box(p, new Vector3(x, pos.y + rows * h, pos.z), new Vector3(w, 0.04f, 0.28f), wood);
            }
        }

        static void StringLights(Builder b, Transform p, float y, float z, float width, Color color)
        {
            var wire = b.Mat(H("2a2a2a"), 0.2f);
            var glow = b.Glow(color, 3.5f);
            Vector3 prev = default;
            for (int i = 0; i <= 18; i++)
            {
                float t = i / 18f;
                var pos = new Vector3((t - 0.5f) * width, y - Mathf.Sin(t * Mathf.PI) * 0.22f, z);
                if (i > 0) b.Rod(p, prev, pos, 0.003f, wire);
                b.Ball(p, pos + Vector3.down * 0.03f, Vector3.one * 0.035f, glow, false);
                prev = pos;
            }
        }

        static void Balloons(Builder b, Transform p, Vector3 center, string[] colors, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var pos = b.InBall(center, new Vector3(0.28f, 0.35f, 0.18f));
                var m = b.Mat(H(colors[i % colors.Length]), 0.65f);
                b.Ball(p, pos, new Vector3(0.2f, 0.25f, 0.2f), m);
                b.Rod(p, pos + Vector3.down * 0.12f, new Vector3(center.x, Mathf.Max(0, center.y - 0.9f), center.z), 0.0025f, b.Mat(H("dddddd")));
            }
        }

        static void Cloud(Builder b, Transform p, Vector3 pos, float s, Color color)
        {
            var m = b.Mat(color, 0f, 0, null, 1, color.linear * 0.35f);
            for (int i = 0; i < 9; i++)
            {
                var x = (i - 4) * 0.11f * s;
                var size = (0.34f - Mathf.Abs(i - 4) * 0.045f) * s * b.R(0.85f, 1.2f);
                b.Ball(p, pos + new Vector3(x, size * 0.25f + b.R(-0.02f, 0.02f) * s, b.R(-0.05f, 0.05f) * s), Vector3.one * size, m, false);
            }
        }

        static void Plush(Builder b, Transform p, Vector3 pos, float s, Color fur) => PropLibrary.Bear(b, p, pos, s, fur);

        static void Softbox(Builder b, Transform p, Vector3 pos, float yaw)
        {
            var black = b.Mat(H("151515"), 0.3f);
            var rot = Quaternion.Euler(0, yaw, 0);
            b.Box(p, pos, new Vector3(0.45f, 0.65f, 0.12f), black, 0.02f, new Vector3(0, yaw, 0));
            b.Box(p, pos + rot * new Vector3(0, 0, 0.07f), new Vector3(0.4f, 0.6f, 0.01f), b.Glow(H("fff6e8"), 1.6f), 0.004f, new Vector3(0, yaw, 0));
            b.Rod(p, pos + Vector3.down * 0.33f, new Vector3(pos.x, 0.05f, pos.z), 0.012f, black);
            for (int i = 0; i < 3; i++)
                b.Rod(p, new Vector3(pos.x, 0.18f, pos.z), new Vector3(pos.x, 0.01f, pos.z) + Quaternion.Euler(0, i * 120, 0) * Vector3.forward * 0.25f, 0.009f, black);
        }

        static void Room(Builder b, Transform p, Color wall, Material floor, float z = -1.5f)
        {
            Floor(b, p, floor, 10);
            Wall(b, p, z, b.Mat(wall, 0.03f, 10));
            b.Box(p, new Vector3(0, 0.05f, z + 0.07f), new Vector3(8, 0.1f, 0.03f), b.Mat(H("f3eee7"), 0.3f));
        }

        static Material Wood(Builder b, string a = "c49a74", string c = "9c7452") => b.Mat(H(a), 0.3f, 1, H(c));

        public static readonly List<BackgroundDef> All = new List<BackgroundDef>
        {
            // ---- 基本スタジオ ----
            B("studio_white", "白ホリゾント", "基本", "清楚 BOOTH 商品 透明感", 0, "f4f5f7", "f4f5f7", "f4f5f7", "ffffff", 1,
                (b, p, d) => Cyc(b, p, H("e9eaec"))),
            B("studio_black", "黒ホリゾント", "基本", "かっこいい ダーク", 8, "232428", "050506", "000000", "ffffff", 1,
                (b, p, d) => Floor(b, p, b.Mat(H("0d0e11"), 0.55f, 0, null, 1, null, 0, H("050506")))),
            B("studio_gray", "グレー", "基本", "自然体 BOOTH かっこいい", 0, "8c8f94", "8c8f94", "8c8f94", "ffffff", 1,
                (b, p, d) => Cyc(b, p, H("8a8d92"))),
            B("gradient_two", "2色グラデーション", "基本", "SNS 透明感", 0, "f7c9d8", "d8d2f4", "b9d8f7", "ffffff", 1, null),
            B("gradient_multi", "多色グラデーション", "基本", "SNS 幻想的 かわいい", 0, "ffd9a8", "f6a9c4", "8f9ae8", "ffffff", 1, null),
            B("radial_spot", "スポット円形", "基本", "SNS かっこいい アイコン", 8, "7d8799", "1b1e26", "1b1e26", "ffffff", 1, null),
            B("chroma_green", "クロマキー", "基本", "素材", 0, "00b140", "00b140", "00b140", "00b140", 1, null),
            B("pastel_dots", "パステル水玉", "基本", "かわいい SNS 元気", 4, "ffe3ee", "ffe9f2", "fff1f6", "ffffff", 0.9f, null),
            B("product", "商品撮影スタジオ", "基本", "BOOTH 商品", 0, "eef0f3", "eef0f3", "eef0f3", "ffffff", 1, (b, p, d) =>
            {
                Cyc(b, p, H("dfe2e6"), 0.25f);
            }),

            // ---- かわいい ----
            B("pink_studio", "ピンクのスタジオ", "かわいい", "かわいい 季節 SNS", 0, "f9c4d4", "f9c4d4", "f9c4d4", "ffffff", 1, (b, p, d) =>
            {
                Cyc(b, p, H("f2b6c9"));
                Balloons(b, p, new Vector3(-0.75f, 1.35f, -1.2f), new[] { "ff8fb1", "ffffff", "ffc2d4" }, 7);
                Balloons(b, p, new Vector3(0.8f, 0.95f, -1.35f), new[] { "ffffff", "ff9dbb", "ffd9a0" }, 5);
                b.Box(p, new Vector3(0.65f, 0.14f, -0.7f), Vector3.one * 0.28f, b.Mat(H("fff5f8"), 0.4f));
                b.Box(p, new Vector3(0.65f, 0.14f, -0.7f), new Vector3(0.05f, 0.29f, 0.29f), b.Mat(H("ff6f9d"), 0.5f));
                b.Box(p, new Vector3(-0.68f, 0.1f, -0.55f), Vector3.one * 0.2f, b.Mat(H("ff9fbe"), 0.4f), 0.01f, new Vector3(0, 30, 0));
            }),
            B("blue_studio", "水色のスタジオ", "かわいい", "かわいい 透明感 清楚", 0, "bfe4f5", "bfe4f5", "bfe4f5", "ffffff", 1, (b, p, d) =>
            {
                Cyc(b, p, H("add8ee"));
                var white = b.Mat(H("f8fcff"), 0.4f);
                b.Object("arch", p, b.Torus(0.06f), white, new Vector3(0, 0.95f, -1.45f), new Vector3(1.5f, 1.5f, 1.5f));
                for (int i = 0; i < 14; i++)
                    b.Ball(p, new Vector3(b.R(-1.3f, 1.3f), b.R(0.3f, 2f), b.R(-1.7f, -1f)), Vector3.one * b.R(0.04f, 0.13f), b.Mat(H("e9f7ff"), 0.9f));
            }),
            B("fluffy_clouds", "ふわふわ雲", "かわいい", "かわいい 幻想的 夢", 1, "f6c8e4", "cdd6fb", "a9d4fb", "fff6fb", 0.9f, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("f3e9fb"), 0f, 6, H("ffffff"), 1, H("8878a0").linear * 0.3f, 0, H("cdd6fb")));
                Cloud(b, p, new Vector3(-0.8f, 0.0f, -0.7f), 1.5f, H("f4eefc"));
                Cloud(b, p, new Vector3(0.85f, 0.0f, -0.9f), 1.8f, H("fbeef7"));
                Cloud(b, p, new Vector3(-0.95f, 1.5f, -2.2f), 1.4f, H("ffffff"));
                Cloud(b, p, new Vector3(1.0f, 1.15f, -2.4f), 1.6f, H("ffffff"));
                Cloud(b, p, new Vector3(0.1f, 2.05f, -2.6f), 1.1f, H("fff4fb"));
            }),
            B("star_moon", "星と月", "かわいい", "かわいい 幻想的 夜 夢", 2, "3b3470", "262458", "12123a", "7b5fc7", 0.8f, (b, p, d) =>
            {
                var gold = b.Glow(H("ffdf8a"), 1.3f);
                for (int i = 0; i < 40; i++)
                {
                    var a = Mathf.Lerp(40, 320, i / 39f) * Mathf.Deg2Rad;
                    var size = Mathf.Sin(i / 39f * Mathf.PI) * 0.17f + 0.015f;
                    b.Ball(p, new Vector3(-0.62f + Mathf.Cos(a) * 0.3f, 1.55f + Mathf.Sin(a) * 0.3f, -1.8f), new Vector3(size, size, 0.05f), gold, false);
                }
                for (int i = 0; i < 11; i++)
                {
                    var pos = new Vector3(b.R(-1.2f, 1.2f), b.R(0.35f, 2.1f), b.R(-1.9f, -1.1f));
                    if (Mathf.Abs(pos.x) < 0.3f) pos.x += 0.55f * Mathf.Sign(pos.x + 0.01f);
                    b.Object("star", p, b.Extrude("star", 0.15f), gold, pos, Vector3.one * b.R(0.07f, 0.17f), new Vector3(0, 0, b.R(-30, 30)), false);
                    b.Rod(p, pos, pos + Vector3.up * 2, 0.0015f, b.Mat(H("8d84c4")));
                }
                Cloud(b, p, new Vector3(0.75f, -0.05f, -1.0f), 1.4f, H("7a6fc0"));
                Cloud(b, p, new Vector3(-0.85f, -0.05f, -1.2f), 1.6f, H("8d7fd0"));
            }),
            B("hearts", "ハート", "かわいい", "かわいい SNS", 9, "ffd6e2", "ffc3d5", "ffb1c9", "ff6f9b", 0.55f, (b, p, d) =>
            {
                for (int i = 0; i < 14; i++)
                {
                    var side = i % 2 == 0 ? -1 : 1;
                    var pos = new Vector3(side * b.R(0.35f, 1.15f), b.R(0.25f, 2f), b.R(-1.6f, -0.7f));
                    var m = b.Mat(H(i % 3 == 0 ? "ffffff" : i % 3 == 1 ? "ff5d8f" : "ff9ab8"), 0.75f);
                    b.Object("heart", p, b.Extrude("heart", 0.22f), m, pos, Vector3.one * b.R(0.08f, 0.22f), new Vector3(0, b.R(-30, 30), b.R(-25, 25)));
                }
            }),
            B("ribbons", "リボン", "かわいい", "かわいい 清楚", 5, "fbeff4", "f8e3ec", "f3d4e2", "ffffff", 0.7f, (b, p, d) =>
            {
                void Ribbon(Vector3 pos, float s, Color color)
                {
                    var m = b.Mat(color, 0.55f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        b.Object("loop", p, b.Torus(0.13f), m, pos + new Vector3(side * s * 0.45f, s * 0.08f, 0), new Vector3(s, s * 0.6f, s), new Vector3(0, 0, side * 18));
                        b.Box(p, pos + new Vector3(side * s * 0.28f, -s * 0.55f, 0), new Vector3(s * 0.2f, s * 0.95f, s * 0.06f), m, 0.008f, new Vector3(0, 0, side * 24));
                    }
                    b.Ball(p, pos, new Vector3(s * 0.34f, s * 0.3f, s * 0.2f), m);
                }
                Ribbon(new Vector3(-0.65f, 1.6f, -1.3f), 0.32f, H("e8698f"));
                Ribbon(new Vector3(0.72f, 1.05f, -1.5f), 0.26f, H("f49ab5"));
                Ribbon(new Vector3(0.45f, 1.95f, -1.8f), 0.18f, H("ffffff"));
                Ribbon(new Vector3(-0.75f, 0.55f, -1.6f), 0.2f, H("f7b7ca"));
            }),
            B("plush_room", "ぬいぐるみの部屋", "かわいい", "かわいい 日常", 0, "f7e6d8", "f7e6d8", "f7e6d8", "ffffff", 1, (b, p, d) =>
            {
                Room(b, p, H("f6dfe2"), Wood(b, "d9b48f", "c09670"));
                Plush(b, p, new Vector3(-0.62f, 0f, -0.9f), 1.5f, H("c99a6b"));
                Plush(b, p, new Vector3(0.68f, 0f, -1.0f), 1.15f, H("f1d9c0"));
                Plush(b, p, new Vector3(0.42f, 0f, -0.55f), 0.7f, H("f5b8c6"));
                b.Box(p, new Vector3(-0.55f, 1.25f, -1.35f), new Vector3(0.7f, 0.03f, 0.2f), Wood(b));
                Plush(b, p, new Vector3(-0.7f, 1.265f, -1.35f), 0.55f, H("b9c9e8"));
                Plush(b, p, new Vector3(-0.38f, 1.265f, -1.35f), 0.45f, H("fff2d8"));
                StringLights(b, p, 2.0f, -1.38f, 2.6f, H("ffd59a"));
                b.Ball(p, new Vector3(0.78f, 0.09f, -0.45f), new Vector3(0.34f, 0.18f, 0.34f), b.Mat(H("ffd1dc"), 0.05f, 10));
            }),
            B("sweets", "お菓子のスタジオ", "かわいい", "かわいい 元気 夢", 4, "fff0d9", "ffe4d0", "ffd9e3", "ffffff", 0.6f, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("ffd9e3"), 0.4f, 2, H("fff6ee")));
                void Macaron(Vector3 pos, float s, Color c)
                {
                    b.Ball(p, pos + Vector3.up * s * 0.17f, new Vector3(s, s * 0.34f, s), b.Mat(c, 0.25f));
                    b.Object("cream", p, b.Cylinder(), b.Mat(H("fff6e8"), 0.2f), pos, new Vector3(s * 0.88f, s * 0.14f, s * 0.88f));
                    b.Ball(p, pos - Vector3.up * s * 0.17f, new Vector3(s, s * 0.34f, s), b.Mat(c, 0.25f));
                }
                string[] cs = { "f7a8c0", "b8e0c8", "fbe08a", "c7b4ee", "a9d8f0" };
                for (int i = 0; i < 5; i++) Macaron(new Vector3(-0.68f, 0.08f + i * 0.13f, -0.95f), 0.3f, H(cs[i]));
                for (int i = 0; i < 3; i++) Macaron(new Vector3(0.66f, 0.07f + i * 0.11f, -0.8f), 0.26f, H(cs[(i + 2) % 5]));
                for (int i = 0; i < 3; i++)
                {
                    var pos = new Vector3(new[] { 0.62f, -0.75f, 0.95f }[i], new[] { 1.35f, 1.7f, 0.85f }[i], -1.5f);
                    for (int k = 0; k < 4; k++)
                        b.Object("lolly", p, b.Torus(0.14f), b.Mat(H(k % 2 == 0 ? cs[i] : "ffffff"), 0.6f), pos, Vector3.one * (0.34f - k * 0.075f));
                    b.Rod(p, pos + Vector3.down * 0.18f, pos + Vector3.down * 0.75f, 0.012f, b.Mat(H("ffffff"), 0.3f));
                }
            }),
            B("flower_room", "花に囲まれた空間", "かわいい", "かわいい 清楚 季節 透明感", 3, "f6efe9", "f3e6ea", "ffffff", "ffd8e2", 0.5f, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("efe3dc"), 0.2f, 0, null, 1, null, 0, H("f3e6ea")));
                string[] cs = { "ffffff", "ffc3d2", "f58fae", "fbe1a5", "d9c2f0" };
                for (int i = 0; i < 90; i++)
                {
                    var side = i % 2 == 0 ? -1 : 1;
                    var x = side * b.R(0.32f, 1.15f);
                    var z = b.R(-1.2f, -0.15f);
                    b.Flower(p, new Vector3(x, 0, z), b.R(0.1f, 0.3f) + (Mathf.Abs(x) - 0.3f) * 0.9f, b.R(0.07f, 0.14f), H(cs[i % cs.Length]));
                }
                b.Scatter(p, 500, b.Mat(H("7fae74"), 0.05f), _ => new Vector3(b.R(0.25f, 1.3f) * (b.R(0, 1) < 0.5f ? -1 : 1), b.R(0, 0.5f), b.R(-1.4f, -0.2f)), 0.08f, 0.14f);
            }),
            B("yume_kawaii", "夢かわいい空間", "かわいい", "かわいい 夢 幻想的", 3, "c9b8f2", "f5c4e6", "bfe6f7", "ffffff", 1, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("e8d9fa"), 0.85f, 0, null, 1, null, 0, H("f5c4e6")));
                var rainbow = new[] { "ff9fb8", "ffc99a", "fff0a0", "b8ecc4", "a9d8ff", "cbb4ff" };
                for (int i = 0; i < rainbow.Length; i++)
                    b.Object("arc", p, b.Torus(0.022f - i * 0.0004f), b.Mat(H(rainbow[i]), 0.6f, 0, null, 1, H(rainbow[i]).linear * 0.25f),
                        new Vector3(0, 0.35f, -1.9f), Vector3.one * (2.4f - i * 0.15f), null, false);
                Cloud(b, p, new Vector3(-0.95f, 0.1f, -1.6f), 1.5f, H("ffffff"));
                Cloud(b, p, new Vector3(0.95f, 0.1f, -1.6f), 1.5f, H("ffffff"));
                for (int i = 0; i < 12; i++)
                    b.Object("star", p, b.Extrude(i % 2 == 0 ? "star" : "heart", 0.18f), b.Mat(H(rainbow[i % 6]), 0.7f, 0, null, 1, H(rainbow[i % 6]).linear * 0.3f),
                        new Vector3((i % 2 == 0 ? -1 : 1) * b.R(0.4f, 1.2f), b.R(0.5f, 2.1f), b.R(-1.6f, -0.9f)), Vector3.one * b.R(0.06f, 0.13f), new Vector3(0, b.R(-30, 30), b.R(-30, 30)), false);
            }),

            // ---- おしゃれ ----
            B("neon", "ネオンライト", "おしゃれ", "かっこいい サイバー ダーク SNS", 8, "1c1433", "07060f", "000000", "ff3fd0", 1, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("0b0a14"), 0.85f, 0, null, 1, null, 0.2f, H("07060f")));
                var pink = b.Glow(H("ff2bc2"), 4f); var cyan = b.Glow(H("22e4ff"), 3.5f);
                b.Object("ring", p, b.Torus(0.012f), pink, new Vector3(0, 1.1f, -1.3f), Vector3.one * 1.35f, null, false);
                b.Object("ring2", p, b.Torus(0.009f), cyan, new Vector3(0.14f, 1.0f, -1.45f), Vector3.one * 1.7f, null, false);
                for (int i = 0; i < 3; i++)
                {
                    b.Rod(p, new Vector3(-1.05f - i * 0.13f, 0.1f, -1.2f), new Vector3(-1.05f - i * 0.13f, 1.5f + i * 0.2f, -1.2f), 0.01f, i % 2 == 0 ? cyan : pink);
                    b.Rod(p, new Vector3(1.05f + i * 0.13f, 0.1f, -1.2f), new Vector3(1.05f + i * 0.13f, 1.9f - i * 0.2f, -1.2f), 0.01f, i % 2 == 0 ? pink : cyan);
                }
            }),
            B("cyber", "サイバーパンク", "おしゃれ", "かっこいい サイバー ダーク 夜", 10, "0a0f24", "161040", "2a0f3f", "1fd8ff", 0.18f, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("0c1020"), 0.8f, 4, H("123a55"), 1, null, 0.3f, H("161040")));
                string[] glows = { "ff2e88", "20e0ff", "8a5bff", "ffb32e" };
                for (int i = 0; i < 16; i++)
                {
                    float x = (i - 7.5f) * 0.42f + b.R(-0.1f, 0.1f), h = b.R(0.7f, 2.6f), z = b.R(-4.2f, -2.8f);
                    b.Box(p, new Vector3(x, h / 2, z), new Vector3(0.34f, h, 0.3f), b.Mat(H("11132a"), 0.4f));
                    var glow = b.Glow(H(glows[i % 4]), 2.2f);
                    for (int w = 0; w < h * 9; w++)
                        if (b.R(0, 1) < 0.35f)
                            b.Box(p, new Vector3(x + b.R(-0.12f, 0.12f), 0.1f + w * 0.11f, z + 0.16f), new Vector3(0.05f, 0.03f, 0.01f), glow, 0.001f);
                }
                b.Box(p, new Vector3(-0.85f, 1.45f, -1.7f), new Vector3(0.42f, 0.16f, 0.02f), b.Glow(H("ff2e88"), 3f));
                b.Box(p, new Vector3(0.9f, 1.0f, -1.9f), new Vector3(0.12f, 0.7f, 0.02f), b.Glow(H("20e0ff"), 3f));
            }),
            B("glass", "ガラス張りの空間", "おしゃれ", "透明感 清楚 自然体", 1, "d8ecf8", "b7dbf5", "8cc4f0", "ffffff", 0.8f, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("d9dee3"), 0.85f, 4, H("b9c0c8"), 0.35f));
                var frame = b.Mat(H("e8ecef"), 0.7f, 0, null, 1, null, 0.6f);
                for (int i = -4; i <= 4; i++) b.Box(p, new Vector3(i * 0.62f, 1.6f, -2.2f), new Vector3(0.035f, 3.2f, 0.05f), frame);
                foreach (var y in new[] { 0.04f, 1.05f, 2.3f }) b.Box(p, new Vector3(0, y, -2.2f), new Vector3(5.6f, 0.035f, 0.05f), frame);
                Plant(b, p, new Vector3(-0.95f, 0, -1.6f), 1.6f);
                Plant(b, p, new Vector3(1.05f, 0, -1.8f), 1.3f);
            }),
            B("monotone", "モノトーン", "おしゃれ", "かっこいい 清楚", 0, "e8e8e8", "d0d0d0", "bdbdbd", "ffffff", 1, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("e4e4e4"), 0.4f, 2, H("232323"), 0.7f, null, 0, H("cfcfcf")));
                var black = b.Mat(H("1b1b1b"), 0.5f); var white = b.Mat(H("f2f2f2"), 0.3f);
                b.Box(p, new Vector3(-0.72f, 0.95f, -1.7f), new Vector3(0.5f, 1.9f, 0.1f), black);
                b.Box(p, new Vector3(0.55f, 0.6f, -1.4f), new Vector3(0.36f, 1.2f, 0.36f), white);
                b.Ball(p, new Vector3(0.55f, 1.36f, -1.4f), Vector3.one * 0.3f, black);
                b.Object("ring", p, b.Torus(0.025f), black, new Vector3(0.15f, 1.5f, -2.0f), Vector3.one * 0.9f);
            }),
            B("concrete", "コンクリート壁", "おしゃれ", "かっこいい エモい 自然体", 0, "8f9093", "8f9093", "8f9093", "ffffff", 1, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("77787b"), 0.2f, 3, H("5e5f63")));
                Wall(b, p, -1.4f, b.Mat(H("9b9c9f"), 0.05f, 3, H("74767a")));
                Plant(b, p, new Vector3(0.82f, 0, -1.05f), 1.4f);
                b.Box(p, new Vector3(-0.72f, 0.2f, -1.0f), new Vector3(0.4f, 0.4f, 0.4f), b.Mat(H("c9b08a"), 0.1f, 1, H("a98e66")));
            }),
            B("lightstands", "撮影ライトスタンド", "おしゃれ", "かっこいい BOOTH 商品 日常", 8, "5b5f68", "1d1f25", "1d1f25", "ffffff", 1, (b, p, d) =>
            {
                Cyc(b, p, H("55585f"));
                Softbox(b, p, new Vector3(-0.9f, 1.45f, -0.85f), 35);
                Softbox(b, p, new Vector3(0.95f, 1.15f, -1.0f), -40);
            }),
            B("geometric", "幾何学模様", "おしゃれ", "SNS かっこいい 元気", 0, "f4d35e", "f4d35e", "f4d35e", "ffffff", 1, (b, p, d) =>
            {
                Cyc(b, p, H("f1c84b"), 0.2f);
                var blue = b.Mat(H("27587f"), 0.3f); var red = b.Mat(H("ee6c4d"), 0.3f); var white = b.Mat(H("f7f3e8"), 0.3f);
                b.Object("disc", p, b.Cylinder(), red, new Vector3(-0.55f, 1.55f, -1.75f), new Vector3(0.75f, 0.06f, 0.75f), new Vector3(90, 0, 0));
                b.Box(p, new Vector3(0.68f, 0.45f, -1.3f), new Vector3(0.42f, 0.9f, 0.3f), blue);
                b.Ball(p, new Vector3(0.68f, 1.03f, -1.3f), Vector3.one * 0.26f, white);
                b.Object("cone", p, b.Cylinder(0.01f), white, new Vector3(-0.72f, 0.3f, -0.9f), new Vector3(0.36f, 0.6f, 0.36f));
                b.Object("ring", p, b.Torus(0.09f), blue, new Vector3(0.6f, 1.75f, -1.9f), Vector3.one * 0.45f);
                for (int i = 0; i < 4; i++) b.Box(p, new Vector3(-1.0f + i * 0.09f, 0.95f, -1.8f), new Vector3(0.035f, 0.5f, 0.035f), white, 0.01f, new Vector3(0, 0, -35));
            }),
            B("mirror_floor", "鏡面床", "おしゃれ", "かっこいい 幻想的 透明感", 8, "8fa3c8", "151a2b", "151a2b", "ffffff", 1, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("1c2233"), 0.95f, 0, null, 1, null, 0.5f, H("151a2b")));
                for (int i = 0; i < 9; i++)
                    b.Box(p, new Vector3((i - 4) * 0.42f, 1.2f, -2.6f - Mathf.Abs(i - 4) * -0.12f), new Vector3(0.025f, 2.4f, 0.025f), b.Glow(H("a9c6ff"), 1.6f), 0.008f);
            }),
            B("sunset_room", "夕日の差し込む部屋", "おしゃれ", "エモい 日常 季節", 0, "d9906a", "d9906a", "d9906a", "ffffff", 1, (b, p, d) =>
            {
                Room(b, p, H("d9a184"), Wood(b, "a96f4c", "7d4b33"));
                Window(b, p, new Vector3(-0.55f, 1.35f, -1.42f), new Vector2(0.85f, 1.15f), H("ffab4f"), 1.5f);
                Curtain(b, p, 0.1f, -1.3f, 2.2f, H("f3d9bd"));
                Plant(b, p, new Vector3(0.75f, 0, -1.05f), 1.3f);
                for (int i = 0; i < 4; i++)
                    b.Box(p, new Vector3(0.45f + i * 0.14f, 1.35f - i * 0.05f, -1.44f), new Vector3(0.07f, 1.1f, 0.005f), b.Glow(H("ffbb77"), 0.55f), 0.001f, new Vector3(0, 0, -18));
            }),
            B("cafe", "カフェ風スタジオ", "おしゃれ", "日常 エモい 自然体 季節", 3, "6b4a37", "7d5941", "8f6a4c", "ffcf8a", 0.5f, (b, p, d) =>
            {
                Floor(b, p, Wood(b, "8a5c3e", "63402c"));
                Wall(b, p, -2.1f, b.Mat(H("a0573f"), 0.05f, 9, H("d8c7b4")));
                Bookshelf(b, p, new Vector3(0.85f, 0.95f, -1.95f), 2, 3);
                Window(b, p, new Vector3(-0.85f, 1.4f, -2.02f), new Vector2(0.8f, 1.0f), H("ffe2ae"), 1.2f);
                var metal = b.Mat(H("2b2b2e"), 0.5f, 0, null, 1, null, 0.7f);
                foreach (var x in new[] { -0.45f, 0.35f })
                {
                    b.Rod(p, new Vector3(x, 2.8f, -1.2f), new Vector3(x, 1.95f, -1.2f), 0.004f, metal);
                    b.Object("shade", p, b.Cylinder(0.3f, false), metal, new Vector3(x, 1.9f, -1.2f), new Vector3(0.24f, 0.13f, 0.24f));
                    b.Ball(p, new Vector3(x, 1.85f, -1.2f), Vector3.one * 0.07f, b.Glow(H("ffc978"), 5f), false);
                }
                b.Object("top", p, b.Cylinder(), Wood(b), new Vector3(0.8f, 0.6f, -1.0f), new Vector3(0.55f, 0.035f, 0.55f));
                b.Rod(p, new Vector3(0.8f, 0, -1.0f), new Vector3(0.8f, 0.59f, -1.0f), 0.025f, metal);
                PropLibrary.Mug(b, p, new Vector3(0.74f, 0.66f, -0.95f), H("f4ead9"));
                Plant(b, p, new Vector3(-0.95f, 0, -1.5f), 1.3f);
            }),

            // ---- 自然 ----
            B("blue_sky", "青空", "自然", "透明感 元気 季節 自然体", 1, "dcefff", "8cc6f5", "3f8fe0", "ffffff", 1, (b, p, d) =>
                Floor(b, p, b.Mat(H("8fbf63"), 0f, 5, H("b9d97f"), 1, null, 0, H("cfe6f5")), 40)),
            B("sunset_sky", "夕焼け", "自然", "エモい 季節 かっこいい", 1, "ffb56b", "f06a7a", "4a4a93", "ffd9a0", 0.75f, (b, p, d) =>
                Floor(b, p, b.Mat(H("5a3d4c"), 0.1f, 7, H("7d5560"), 1, null, 0, H("e98a72")), 40)),
            B("night_sky", "星空", "自然", "夜 幻想的 エモい", 2, "273766", "101a40", "040818", "3f5fb0", 1, (b, p, d) =>
                Floor(b, p, b.Mat(H("18203a"), 0.05f, 5, H("222c4c"), 1, null, 0, H("1c2850")), 40)),
            B("sakura", "桜", "自然", "季節 清楚 かわいい 透明感", 1, "ffeef2", "cfe4fa", "9ecbf2", "ffffff", 0.6f, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("cdb8a8"), 0f, 7, H("e8d8cc"), 1, null, 0, H("f2dfe6")), 40);
                var a = H("ffc3d4"); var c = H("ffe4ec");
                b.Tree(p, new Vector3(-1.25f, 0, -2.2f), 2.7f, a, c, 1400);
                b.Tree(p, new Vector3(1.4f, 0, -3.0f), 3.0f, c, a, 1400);
                b.Tree(p, new Vector3(0.1f, 0, -5.5f), 3.2f, a, c, 900);
                b.Scatter(p, 90, b.Mat(a, 0.1f, 0, null, 1, a.linear * 0.3f), _ => new Vector3(b.R(-1.3f, 1.3f), b.R(0.1f, 2.3f), b.R(-1.8f, -0.35f)), 0.02f, 0.035f);
                b.Scatter(p, 500, b.Mat(c, 0.05f), _ => new Vector3(b.R(-2f, 2f), 0.004f, b.R(-2.5f, 1f)), 0.02f, 0.04f);
            }),
            B("autumn", "紅葉", "自然", "季節 エモい 自然体", 3, "f3dcae", "d9a05b", "b9d0e0", "ffdf9a", 0.6f, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("8a6844"), 0f, 7, H("a8804f"), 1, null, 0, H("c99a5e")), 40);
                var a = H("e0552b"); var c = H("f2a22c");
                b.Tree(p, new Vector3(-1.3f, 0, -2.3f), 2.6f, a, c, 1200, "star");
                b.Tree(p, new Vector3(1.35f, 0, -2.8f), 2.9f, c, a, 1200, "star");
                b.Tree(p, new Vector3(0.2f, 0, -5.0f), 3.0f, a, H("c23a24"), 800, "star");
                b.Scatter(p, 700, b.Mat(H("d9662a"), 0.05f), _ => new Vector3(b.R(-2.2f, 2.2f), 0.005f, b.R(-2.8f, 1f)), 0.04f, 0.08f, "star");
                b.Scatter(p, 45, b.Mat(a, 0.1f, 0, null, 1, a.linear * 0.2f), _ => new Vector3(b.R(-1.3f, 1.3f), b.R(0.1f, 2.2f), b.R(-1.8f, -0.35f)), 0.035f, 0.06f, "star");
            }),
            B("snow", "雪景色", "自然", "季節 透明感 清楚", 1, "e8eef8", "b9c8e4", "8298c4", "ffffff", 0.8f, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("dfe6f2"), 0.15f, 6, H("f7f9ff"), 1, null, 0, H("c9d5ea")), 40);
                void Pine(Vector3 pos, float h)
                {
                    var green = b.Mat(H("2f5348"), 0.05f); var snow = b.Mat(H("eef3fc"), 0.1f);
                    for (int i = 0; i < 4; i++)
                    {
                        var y = h * (0.2f + i * 0.2f); var w = h * (0.55f - i * 0.11f);
                        b.Object("pine", p, b.Cylinder(0.05f), green, pos + Vector3.up * y, new Vector3(w, h * 0.3f, w));
                        b.Object("cap", p, b.Cylinder(0.05f), snow, pos + Vector3.up * (y + h * 0.08f), new Vector3(w * 0.66f, h * 0.15f, w * 0.66f));
                    }
                }
                Pine(new Vector3(-1.2f, 0, -2.6f), 1.8f); Pine(new Vector3(1.35f, 0, -3.2f), 2.3f);
                Pine(new Vector3(-2.2f, 0, -4.5f), 2.5f); Pine(new Vector3(0.5f, 0, -5.5f), 2.0f);
                var flake = b.Mat(H("ffffff"), 0f, 0, null, 1, Color.white * 0.45f);
                b.Scatter(p, 260, flake, _ => new Vector3(b.R(-1.6f, 1.6f), b.R(0f, 2.6f), b.R(-2.5f, 0.3f)), 0.008f, 0.022f, "ball");
                b.Scatter(p, 8, flake, _ => new Vector3(b.R(-0.7f, 0.7f), b.R(0.2f, 1.7f), b.R(0.9f, 1.4f)), 0.012f, 0.02f, "ball");
            }),
            B("beach", "海辺", "自然", "季節 元気 透明感", 1, "d5f1fb", "8fd0f5", "3b97e6", "ffffff", 0.9f, (b, p, d) =>
            {
                b.Object("sand", p, b.Plane(), b.Mat(H("ecd9ae"), 0f, 7, H("f7ead0")), new Vector3(0, 0, 6), new Vector3(40, 1, 16), null, false);
                b.Object("sea", p, b.Plane(), b.Mat(H("1f8fc4"), 0.75f, 8, H("5cc9da"), 1, null, 0, H("a9dcf2")), new Vector3(0, -0.005f, -12), new Vector3(60, 1, 20), null, false);
                b.Box(p, new Vector3(0, 0.002f, -2.02f), new Vector3(40, 0.008f, 0.12f), b.Mat(H("ffffff"), 0.3f, 7, H("e6f6fa"), 4));
                var trunk = b.Mat(H("8b6a4a"), 0.05f, 3, H("6d5038"), 5);
                b.Rod(p, new Vector3(-1.55f, 0, -1.7f), new Vector3(-1.25f, 2.3f, -1.8f), 0.05f, trunk);
                var leaf = b.Mat(H("3f9a5a"), 0.2f);
                for (int i = 0; i < 9; i++)
                {
                    var rot = Quaternion.Euler(b.R(0, 25), i * 40, 0);
                    var go = b.Object("frond", p, b.Extrude("petal", 0.02f), leaf, new Vector3(-1.25f, 2.3f, -1.8f) + rot * Vector3.forward * 0.4f, new Vector3(0.3f, 0.95f, 0.3f));
                    go.transform.localRotation = rot * Quaternion.Euler(90, 0, 0);
                }
                b.Ball(p, new Vector3(0.75f, 0.13f, -0.8f), Vector3.one * 0.26f, b.Mat(H("ff6f61"), 0.5f));
                b.Object("star", p, b.Extrude("star", 0.15f), b.Mat(H("f09a6a"), 0.2f), new Vector3(0.45f, 0.015f, -0.2f), Vector3.one * 0.14f, new Vector3(90, 20, 0));
            }),
            B("forest", "森林", "自然", "自然体 清楚 幻想的", 3, "3d5a35", "6f9255", "c9e2b4", "e9ffc4", 0.8f, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("4a6b32"), 0f, 5, H("6f8f45"), 1, null, 0, H("5d7a48")), 40);
                var bark = b.Mat(H("4f3b2c"), 0.05f, 3, H("332519"), 4);
                for (int i = 0; i < 22; i++)
                {
                    var x = (i % 2 == 0 ? -1 : 1) * b.R(0.75f, 3.2f); var z = b.R(-6f, -1.6f);
                    b.Object("trunk", p, b.Cylinder(0.7f), bark, new Vector3(x, 1.8f, z), new Vector3(b.R(0.14f, 0.3f), 3.6f, b.R(0.14f, 0.3f)));
                }
                b.Scatter(p, 1800, b.Mat(H("5f9a45"), 0.1f), _ => new Vector3(b.R(-3.5f, 3.5f), b.R(2.0f, 3.4f), b.R(-6f, -1.5f)), 0.1f, 0.24f);
                b.Scatter(p, 700, b.Mat(H("7cab4c"), 0.05f), _ => new Vector3(b.R(0.5f, 2.5f) * (b.R(0, 1) < 0.5f ? -1 : 1), b.R(0, 0.25f), b.R(-3f, -0.4f)), 0.07f, 0.16f);
            }),
            B("flower_field", "花畑", "自然", "季節 かわいい 透明感 元気", 1, "fff3e0", "bfe1fb", "6db2f0", "ffffff", 0.9f, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("7fae52"), 0f, 5, H("a6cc6c"), 1, null, 0, H("cfe0c0")), 40);
                string[] cs = { "ffffff", "ffd23f", "ff8fb1", "b48ce8" };
                for (int k = 0; k < cs.Length; k++)
                {
                    var c = H(cs[k]);
                    b.Scatter(p, 420, b.Mat(c, 0.1f, 0, null, 1, c.linear * 0.12f), _ =>
                    {
                        var pos = new Vector3(b.R(-3f, 3f), b.R(0.03f, 0.14f), b.R(-5f, 1.2f));
                        if (pos.x * pos.x + pos.z * pos.z < 0.09f) pos.x += 0.5f;
                        return pos;
                    }, 0.025f, 0.06f, "star");
                }
                for (int i = 0; i < 24; i++)
                    b.Flower(p, new Vector3((i % 2 == 0 ? -1 : 1) * b.R(0.35f, 1.3f), 0, b.R(-1.3f, -0.3f)), b.R(0.12f, 0.35f), b.R(0.07f, 0.12f), H(cs[i % 4]));
            }),
            B("fantasy_night", "幻想的な夜空", "自然", "幻想的 夜 夢", 6, "1d2a55", "121a40", "7b4fd0", "3dffc6", 0.9f, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("141c3a"), 0.9f, 0, null, 1, null, 0.3f, H("1d2a55")), 40);
                var orb = b.Glow(H("9fe8ff"), 3f);
                for (int i = 0; i < 46; i++)
                    b.Ball(p, new Vector3(b.R(-1.5f, 1.5f), b.R(0.05f, 2.2f), b.R(-2.5f, -0.4f)), Vector3.one * b.R(0.006f, 0.026f), orb, false);
            }),

            // ---- 室内 ----
            B("bedroom", "シンプルな寝室", "室内", "日常 自然体 清楚", 0, "e8e2da", "e8e2da", "e8e2da", "ffffff", 1, (b, p, d) =>
            {
                Room(b, p, H("e6ded2"), Wood(b, "cfae8a", "b28d68"));
                var wood = Wood(b, "b9926c", "93704f"); var sheet = b.Mat(H("f8f6f2"), 0.05f, 10); var blanket = b.Mat(H("a9bccd"), 0.05f, 10);
                b.Box(p, new Vector3(-0.45f, 0.16f, -1.0f), new Vector3(1.3f, 0.24f, 0.8f), wood);
                b.Box(p, new Vector3(-0.45f, 0.34f, -1.0f), new Vector3(1.26f, 0.16f, 0.76f), sheet, 0.06f);
                b.Box(p, new Vector3(-0.2f, 0.4f, -0.98f), new Vector3(0.8f, 0.09f, 0.8f), blanket, 0.04f);
                b.Box(p, new Vector3(-0.9f, 0.48f, -1.05f), new Vector3(0.32f, 0.13f, 0.52f), sheet, 0.065f);
                b.Box(p, new Vector3(-1.14f, 0.45f, -1.0f), new Vector3(0.07f, 0.8f, 0.82f), wood);
                Window(b, p, new Vector3(0.6f, 1.45f, -1.42f), new Vector2(0.65f, 0.85f), H("d8efff"), 1.25f);
                Curtain(b, p, 1.12f, -1.3f, 2.3f, H("eadfd0"));
                Plant(b, p, new Vector3(0.78f, 0, -0.95f), 1.1f);
            }),
            B("living", "リビング", "室内", "日常 自然体", 0, "e9e1d3", "e9e1d3", "e9e1d3", "ffffff", 1, (b, p, d) =>
            {
                Room(b, p, H("e3dccd"), Wood(b));
                PropLibrary.Sofa(b, p, new Vector3(0, 0, -1.0f), 1.5f, 0.36f, H("7f9a8f"));
                b.Box(p, new Vector3(0, 0.006f, -0.2f), new Vector3(1.8f, 0.012f, 1.2f), b.Mat(H("d9c3a5"), 0f, 10));
                b.Box(p, new Vector3(-0.45f, 1.45f, -1.43f), new Vector3(0.45f, 0.58f, 0.03f), Wood(b, "8a6244", "6d4a32"));
                b.Box(p, new Vector3(-0.45f, 1.45f, -1.41f), new Vector3(0.38f, 0.5f, 0.01f), b.Mat(H("f0b7a4"), 0.1f));
                b.Box(p, new Vector3(0.18f, 1.55f, -1.43f), new Vector3(0.34f, 0.34f, 0.03f), b.Mat(H("2f4550"), 0.2f));
                Plant(b, p, new Vector3(1.02f, 0, -0.9f), 1.7f);
                b.Rod(p, new Vector3(-1.05f, 0, -1.1f), new Vector3(-1.05f, 1.35f, -1.1f), 0.012f, b.Mat(H("333333"), 0.5f));
                b.Object("shade", p, b.Cylinder(0.65f, false), b.Mat(H("fff0d0"), 0f, 0, null, 1, H("ffd590").linear * 0.8f), new Vector3(-1.05f, 1.42f, -1.1f), new Vector3(0.34f, 0.24f, 0.34f));
            }),
            B("classroom", "教室", "室内", "日常 季節 エモい 清楚", 0, "d9d5c6", "d9d5c6", "d9d5c6", "ffffff", 1, (b, p, d) =>
            {
                Floor(b, p, Wood(b, "b98a5c", "956a42"), 12);
                Wall(b, p, -2.3f, b.Mat(H("e2ddcd"), 0.03f, 10));
                b.Box(p, new Vector3(-0.35f, 1.35f, -2.22f), new Vector3(2.1f, 0.95f, 0.04f), b.Mat(H("2f5a48"), 0.15f, 3, H("2a4f40")));
                b.Box(p, new Vector3(-0.35f, 0.85f, -2.18f), new Vector3(2.16f, 0.05f, 0.1f), Wood(b));
                b.Box(p, new Vector3(-0.35f, 1.85f, -2.2f), new Vector3(2.16f, 0.05f, 0.06f), Wood(b));
                for (int i = 0; i < 9; i++)
                    b.Box(p, new Vector3(-1.1f + i * 0.09f + b.R(0, 0.3f), 1.15f + b.R(0, 0.5f), -2.19f), new Vector3(b.R(0.06f, 0.22f), 0.008f, 0.002f), b.Mat(H("e9eee8")), 0.001f);
                Window(b, p, new Vector3(1.3f, 1.45f, -2.22f), new Vector2(0.95f, 1.2f), H("d4ecff"), 1.3f);
                var metal = b.Mat(H("8a9096"), 0.6f, 0, null, 1, null, 0.7f);
                foreach (var pos in new[] { new Vector3(-0.85f, 0, -0.95f), new Vector3(0.8f, 0, -1.1f), new Vector3(-1.0f, 0, -1.75f), new Vector3(0.45f, 0, -1.75f) })
                {
                    b.Box(p, pos + Vector3.up * 0.56f, new Vector3(0.5f, 0.03f, 0.38f), Wood(b, "d9b184", "c29665"));
                    for (int x = -1; x <= 1; x += 2)
                        for (int z = -1; z <= 1; z += 2)
                            b.Rod(p, pos + new Vector3(x * 0.21f, 0, z * 0.15f), pos + new Vector3(x * 0.21f, 0.55f, z * 0.15f), 0.012f, metal);
                }
            }),
            B("library", "図書館", "室内", "日常 清楚 エモい", 0, "4a3526", "4a3526", "4a3526", "ffffff", 1, (b, p, d) =>
            {
                Floor(b, p, Wood(b, "6e4a30", "4f331f"), 12);
                Wall(b, p, -1.85f, b.Mat(H("4a3526"), 0.1f, 1, H("3a281c")));
                Bookshelf(b, p, new Vector3(0, 0.12f, -1.65f), 5, 7);
                b.Ball(p, new Vector3(-0.75f, 1.55f, -1.3f), Vector3.one * 0.09f, b.Glow(H("ffcf85"), 4f), false);
                b.Ball(p, new Vector3(0.9f, 1.3f, -1.3f), Vector3.one * 0.07f, b.Glow(H("ffcf85"), 4f), false);
            }),
            B("window_side", "窓際", "室内", "清楚 透明感 朝 自然体 日常", 0, "eae6de", "eae6de", "eae6de", "ffffff", 1, (b, p, d) =>
            {
                Room(b, p, H("ece7dc"), Wood(b, "d8bd9a", "bd9f7b"), -1.25f);
                Window(b, p, new Vector3(0, 1.3f, -1.17f), new Vector2(1.35f, 1.35f), H("e6f4ff"), 1.3f);
                Curtain(b, p, -0.9f, -1.05f, 2.4f, H("fbf7ef"));
                Curtain(b, p, 0.9f, -1.05f, 2.4f, H("fbf7ef"));
                Plant(b, p, new Vector3(-0.62f, 0, -0.85f), 1.1f);
                b.Flower(p, new Vector3(0.45f, 0.64f, -1.05f), 0.16f, 0.09f, H("ffffff"));
                b.Object("vase", p, b.Cylinder(0.7f), b.Mat(H("a9cfe0"), 0.85f), new Vector3(0.45f, 0.68f, -1.06f), new Vector3(0.09f, 0.15f, 0.09f));
            }),
            B("gaming", "ゲーミングルーム", "室内", "サイバー 日常 かっこいい 夜", 0, "17162a", "17162a", "17162a", "ffffff", 1, (b, p, d) =>
            {
                Room(b, p, H("1d1b33"), b.Mat(H("22222c"), 0.35f, 10), -1.45f);
                var dark = b.Mat(H("121216"), 0.45f);
                b.Box(p, new Vector3(-0.3f, 0.68f, -1.1f), new Vector3(1.35f, 0.04f, 0.52f), dark);
                foreach (var x in new[] { -0.93f, 0.33f }) b.Box(p, new Vector3(x, 0.33f, -1.1f), new Vector3(0.05f, 0.66f, 0.45f), dark);
                for (int i = 0; i < 2; i++)
                {
                    var x = -0.58f + i * 0.6f;
                    b.Box(p, new Vector3(x, 1.0f, -1.24f), new Vector3(0.54f, 0.32f, 0.03f), dark);
                    b.Box(p, new Vector3(x, 1.0f, -1.22f), new Vector3(0.5f, 0.28f, 0.005f), b.Glow(H(i == 0 ? "4a7bff" : "b45cff"), 1.1f), 0.001f);
                    b.Rod(p, new Vector3(x, 0.7f, -1.24f), new Vector3(x, 0.86f, -1.25f), 0.018f, dark);
                }
                b.Box(p, new Vector3(-0.3f, 0.715f, -0.95f), new Vector3(0.44f, 0.025f, 0.15f), b.Mat(H("26262e"), 0.4f, 0, null, 1, H("7a3cff").linear * 0.4f));
                b.Box(p, new Vector3(0, 2.05f, -1.38f), new Vector3(2.8f, 0.02f, 0.02f), b.Glow(H("ff3fc8"), 3f));
                b.Box(p, new Vector3(0, 0.08f, -1.36f), new Vector3(2.8f, 0.02f, 0.02f), b.Glow(H("2fd8ff"), 3f));
                for (int i = 0; i < 5; i++)
                    b.Object("hex", p, b.Cylinder(), b.Glow(H(i % 2 == 0 ? "2fd8ff" : "ff3fc8"), 1.2f), new Vector3(0.65f + (i % 2) * 0.18f, 1.25f + i * 0.14f, -1.38f), new Vector3(0.18f, 0.01f, 0.18f), new Vector3(90, 0, 0));
            }),
            B("sofa_room", "ソファのある部屋", "室内", "日常 かわいい 自然体", 0, "f1e4da", "f1e4da", "f1e4da", "ffffff", 1, (b, p, d) =>
            {
                Room(b, p, H("efdcd2"), Wood(b, "c7a07c", "a98260"), -1.35f);
                PropLibrary.Sofa(b, p, new Vector3(0.05f, 0, -0.85f), 1.35f, 0.34f, H("e3a79b"));
                PropLibrary.Cushion(b, p, new Vector3(-0.42f, 0.47f, -0.92f), H("f8ece0"));
                PropLibrary.Cushion(b, p, new Vector3(0.5f, 0.47f, -0.92f), H("9fb7a5"));
                StringLights(b, p, 1.85f, -1.25f, 2.4f, H("ffdca8"));
                Plant(b, p, new Vector3(-1.05f, 0, -0.95f), 1.5f);
            }),
            B("antique", "アンティーク風の部屋", "室内", "清楚 ダーク 幻想的 エモい", 0, "3a2a2c", "3a2a2c", "3a2a2c", "ffffff", 1, (b, p, d) =>
            {
                Floor(b, p, b.Mat(H("5b3b2a"), 0.45f, 2, H("46291c"), 0.8f), 12);
                Wall(b, p, -1.55f, b.Mat(H("5a2f36"), 0.08f, 10));
                var gold = b.Mat(H("b8954f"), 0.65f, 0, null, 1, null, 0.8f);
                b.Box(p, new Vector3(0, 0.82f, -1.47f), new Vector3(3.5f, 0.035f, 0.04f), gold);
                for (int i = -3; i <= 3; i++) b.Box(p, new Vector3(i * 0.45f, 0.41f, -1.48f), new Vector3(0.34f, 0.6f, 0.02f), b.Mat(H("4a2a22"), 0.35f, 1, H("3a2019")));
                b.Object("frame", p, b.Torus(0.055f), gold, new Vector3(-0.55f, 1.55f, -1.45f), new Vector3(0.55f, 0.72f, 0.55f));
                b.Object("mirror", p, b.Cylinder(), b.Mat(H("9fb0bd"), 0.92f, 0, null, 1, null, 0.8f), new Vector3(-0.55f, 1.55f, -1.49f), new Vector3(0.52f, 0.01f, 0.68f), new Vector3(90, 0, 0));
                foreach (var x in new[] { 0.55f, 0.95f })
                {
                    b.Rod(p, new Vector3(x, 0.84f, -1.3f), new Vector3(x, 1.2f, -1.3f), 0.012f, gold);
                    b.Object("candle", p, b.Cylinder(), b.Mat(H("f3ead6"), 0.2f), new Vector3(x, 1.27f, -1.3f), new Vector3(0.035f, 0.14f, 0.035f));
                    b.Ball(p, new Vector3(x, 1.37f, -1.3f), new Vector3(0.022f, 0.045f, 0.022f), b.Glow(H("ffb347"), 6f), false);
                }
                b.Box(p, new Vector3(0.75f, 0.83f, -1.3f), new Vector3(0.65f, 0.03f, 0.22f), b.Mat(H("4a2a22"), 0.4f));
                Curtain(b, p, -1.15f, -1.35f, 2.3f, H("7d2434"));
                Curtain(b, p, 1.3f, -1.35f, 2.3f, H("7d2434"));
            }),

            new BackgroundDef { id = "transparent", name = "透明背景", category = "基本", tags = new[] { "素材", "BOOTH" },
                transparent = true, c1 = Color.clear, c2 = Color.clear, c3 = Color.clear },
            new BackgroundDef { id = "image", name = "画像背景", category = "基本", tags = new[] { "素材" }, mode = 7,
                c1 = Color.gray, c2 = Color.gray, c3 = Color.gray, amount = 0 },
        };

        public static BackgroundDef Get(string id) => All.FirstOrDefault(b => b.id == id) ?? All[0];
    }
}

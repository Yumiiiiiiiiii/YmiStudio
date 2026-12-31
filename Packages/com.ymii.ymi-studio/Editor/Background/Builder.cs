using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ymi.PhotoStudio
{
    /// <summary>手続き生成の形状とマテリアル。生成物はすべてStageが所有する。</summary>
    public sealed class Builder
    {
        readonly Stage stage;
        readonly Shader setShader;
        readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        System.Random random = new System.Random(1);

        public Builder(Stage stage)
        {
            this.stage = stage;
            setShader = Shader.Find("Hidden/YmiPhotoStudio/Set");
        }

        public void Seed(int seed) => random = new System.Random(seed);
        public float R(float a, float b) => a + (float)random.NextDouble() * (b - a);

        public static Color Hex(string hex) => ColorUtility.TryParseHtmlString("#" + hex, out var c) ? c : Color.magenta;

        public Material Mat(Color color, float smooth = 0.15f, int pattern = 0, Color? color2 = null,
            float scale = 1, Color? emission = null, float metal = 0, Color? fadeTo = null)
        {
            var key = $"{color}|{smooth}|{pattern}|{color2}|{scale}|{emission}|{metal}|{fadeTo}";
            if (materials.TryGetValue(key, out var m) && m != null) return m;
            m = stage.Own(new Material(setShader));
            m.SetColor("_Color", color);
            m.SetColor("_Color2", color2 ?? color);
            m.SetColor("_Emission", emission ?? Color.black);
            m.SetFloat("_Smooth", smooth);
            m.SetFloat("_Metal", metal);
            m.SetFloat("_Pattern", pattern);
            m.SetFloat("_Scale", scale);
            if (fadeTo.HasValue) { m.SetColor("_FadeColor", fadeTo.Value); m.SetFloat("_FadeStart", 2.5f); m.SetFloat("_FadeEnd", 9f); }
            materials[key] = m;
            return m;
        }

        public Material Glow(Color color, float power = 2f) => Mat(Color.black, 0, 0, null, 1, color.linear * power);

        public GameObject Object(string name, Transform parent, Mesh mesh, Material mat, Vector3 pos,
            Vector3? scale = null, Vector3? euler = null, bool cast = true)
        {
            var go = stage.NewObject(name, parent);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = cast ? ShadowCastingMode.On : ShadowCastingMode.Off;
            go.transform.localPosition = pos;
            go.transform.localScale = scale ?? Vector3.one;
            go.transform.localRotation = Quaternion.Euler(euler ?? Vector3.zero);
            return go;
        }

        Mesh Cached(string key, Func<Mesh> make)
        {
            if (meshes.TryGetValue(key, out var m) && m != null) return m;
            m = stage.Own(make());
            meshes[key] = m;
            return m;
        }

        static Mesh Make(List<Vector3> v, List<int> t)
        {
            var m = new Mesh { indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        static void Grid(List<int> t, int cols, int rows, int start, bool flip = false)
        {
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
            {
                int a = start + y * (cols + 1) + x, b = a + 1, c = a + cols + 1, d = c + 1;
                if (flip) t.AddRange(new[] { a, b, c, b, d, c });
                else t.AddRange(new[] { a, c, b, b, c, d });
            }
        }

        /// <summary>角を丸めた箱。寸法は実寸。</summary>
        public Mesh RoundBox(Vector3 size, float radius)
        {
            return Cached($"box{size}{radius}", () =>
            {
                radius = Mathf.Min(radius, Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * 0.5f);
                var v = new List<Vector3>(); var t = new List<int>(); var n = new List<Vector3>();
                var half = size * 0.5f; var inner = half - Vector3.one * radius;
                const int seg = 4;
                float[] Steps(float h, float i)
                {
                    var list = new List<float>();
                    for (int k = 0; k <= seg; k++) list.Add(Mathf.Lerp(-h, -i, k / (float)seg));
                    for (int k = 0; k <= seg; k++) list.Add(Mathf.Lerp(i, h, k / (float)seg));
                    return list.ToArray();
                }
                for (int axis = 0; axis < 3; axis++)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    int u = (axis + 1) % 3, w = (axis + 2) % 3;
                    var us = Steps(half[u], inner[u]); var ws = Steps(half[w], inner[w]);
                    int start = v.Count;
                    foreach (var b in ws)
                    foreach (var a in us)
                    {
                        var p = Vector3.zero; p[axis] = half[axis] * sign; p[u] = a; p[w] = b;
                        var c = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                        var normal = (p - c).normalized;
                        v.Add(c + normal * radius); n.Add(normal);
                    }
                    Grid(t, us.Length - 1, ws.Length - 1, start, sign > 0);
                }
                var mesh = Make(v, t);
                mesh.SetNormals(n);
                return mesh;
            });
        }

        public GameObject Box(Transform p, Vector3 pos, Vector3 size, Material m, float radius = 0.01f, Vector3? euler = null) =>
            Object("box", p, RoundBox(size, radius), m, pos, null, euler);

        /// <summary>高さ1、下半径0.5の円柱/円錐台。原点は中心。</summary>
        public Mesh Cylinder(float topRatio = 1f, bool caps = true)
        {
            return Cached($"cyl{topRatio}{caps}", () =>
            {
                const int seg = 32;
                var v = new List<Vector3>(); var t = new List<int>();
                for (int y = 0; y <= 1; y++)
                    for (int i = 0; i <= seg; i++)
                    {
                        var a = i * Mathf.PI * 2 / seg;
                        var r = y == 0 ? 0.5f : 0.5f * topRatio;
                        v.Add(new Vector3(Mathf.Cos(a) * r, y - 0.5f, Mathf.Sin(a) * r));
                    }
                Grid(t, seg, 1, 0);
                if (caps)
                    for (int y = 0; y <= 1; y++)
                    {
                        int c = v.Count;
                        var r = y == 0 ? 0.5f : 0.5f * topRatio;
                        v.Add(new Vector3(0, y - 0.5f, 0));
                        for (int i = 0; i <= seg; i++)
                        {
                            var a = i * Mathf.PI * 2 / seg;
                            v.Add(new Vector3(Mathf.Cos(a) * r, y - 0.5f, Mathf.Sin(a) * r));
                        }
                        for (int i = 1; i <= seg; i++)
                            t.AddRange(y == 1 ? new[] { c, c + i + 1, c + i } : new[] { c, c + i, c + i + 1 });
                    }
                return Make(v, t);
            });
        }

        public GameObject Rod(Transform p, Vector3 a, Vector3 b, float radius, Material m)
        {
            var go = Object("rod", p, Cylinder(), m, (a + b) * 0.5f, new Vector3(radius * 2, Vector3.Distance(a, b), radius * 2));
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
            return go;
        }

        /// <summary>直径1の球。</summary>
        public Mesh Sphere() => Cached("sphere", () =>
        {
            const int cols = 24, rows = 16;
            var v = new List<Vector3>(); var t = new List<int>();
            for (int y = 0; y <= rows; y++)
                for (int x = 0; x <= cols; x++)
                {
                    float lat = Mathf.PI * (y / (float)rows - 0.5f), lon = x * Mathf.PI * 2 / cols;
                    v.Add(new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon)) * 0.5f);
                }
            Grid(t, cols, rows, 0);
            var mesh = Make(v, t);
            var n = new List<Vector3>(); foreach (var p in v) n.Add(p.normalized);
            mesh.SetNormals(n);
            return mesh;
        });

        public GameObject Ball(Transform p, Vector3 pos, Vector3 size, Material m, bool cast = true) =>
            Object("ball", p, Sphere(), m, pos, size, null, cast);

        public Mesh Torus(float tube) => Cached($"torus{tube}", () =>
        {
            const int cols = 64, rows = 12;
            var v = new List<Vector3>(); var t = new List<int>();
            for (int y = 0; y <= rows; y++)
                for (int x = 0; x <= cols; x++)
                {
                    float a = x * Mathf.PI * 2 / cols, b = y * Mathf.PI * 2 / rows;
                    var r = 0.5f + Mathf.Cos(b) * tube;
                    v.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, Mathf.Sin(b) * tube));
                }
            Grid(t, cols, rows, 0, true);
            return Make(v, t);
        });

        /// <summary>押し出した2D輪郭(ハート/星/花びら)。大きさ約1。</summary>
        public Mesh Extrude(string shape, float depth)
        {
            return Cached($"ext{shape}{depth}", () =>
            {
                var outline = new List<Vector2>();
                const int seg = 60;
                for (int i = 0; i < seg; i++)
                {
                    float a = i * Mathf.PI * 2 / seg;
                    if (shape == "heart")
                    {
                        var s = Mathf.Sin(a);
                        outline.Add(new Vector2(16 * s * s * s, 13 * Mathf.Cos(a) - 5 * Mathf.Cos(2 * a) - 2 * Mathf.Cos(3 * a) - Mathf.Cos(4 * a)) / 32f);
                    }
                    else if (shape == "star")
                    {
                        var k = i / (seg / 10f);
                        int k0 = Mathf.FloorToInt(k);
                        Vector2 P(int n) { var ang = n * Mathf.PI / 5; var r = n % 2 == 0 ? 0.5f : 0.23f; return new Vector2(Mathf.Sin(ang), Mathf.Cos(ang)) * r; }
                        outline.Add(Vector2.Lerp(P(k0), P(k0 + 1), k - k0));
                    }
                    else // petal
                        outline.Add(new Vector2(Mathf.Sin(a) * 0.32f * (1 - 0.3f * Mathf.Cos(a)), Mathf.Cos(a) * 0.5f));
                }
                var v = new List<Vector3>(); var t = new List<int>();
                for (int side = 0; side < 2; side++)
                {
                    float z = side == 0 ? depth / 2 : -depth / 2;
                    int c = v.Count;
                    v.Add(new Vector3(0, 0, z * 1.6f));
                    foreach (var p in outline) v.Add(new Vector3(p.x, p.y, z));
                    for (int i = 0; i < seg; i++)
                    {
                        int a = c + 1 + i, b = c + 1 + (i + 1) % seg;
                        t.AddRange(side == 0 ? new[] { c, b, a } : new[] { c, a, b });
                    }
                }
                for (int i = 0; i < seg; i++)
                {
                    int j = (i + 1) % seg;
                    int s = v.Count;
                    v.Add(new Vector3(outline[i].x, outline[i].y, depth / 2)); v.Add(new Vector3(outline[j].x, outline[j].y, depth / 2));
                    v.Add(new Vector3(outline[i].x, outline[i].y, -depth / 2)); v.Add(new Vector3(outline[j].x, outline[j].y, -depth / 2));
                    t.AddRange(new[] { s, s + 1, s + 2, s + 1, s + 3, s + 2 });
                }
                return Make(v, t);
            });
        }

        /// <summary>撮影用ホリゾント。床からカーブして壁になる。</summary>
        public Mesh Cyclorama() => Cached("cyc", () =>
        {
            var profile = new List<Vector2> { new Vector2(12, 0), new Vector2(4, 0), new Vector2(1, 0) };
            const float radius = 1.1f, start = -1.0f;
            for (int i = 0; i <= 16; i++)
            {
                var a = i * Mathf.PI / 2 / 16;
                profile.Add(new Vector2(start - Mathf.Sin(a) * radius, radius - Mathf.Cos(a) * radius));
            }
            profile.Add(new Vector2(start - radius, 9f));
            var v = new List<Vector3>(); var t = new List<int>();
            const int cols = 2;
            foreach (var p in profile)
                for (int x = 0; x <= cols; x++) v.Add(new Vector3((x / (float)cols - 0.5f) * 20, p.y, p.x));
            Grid(t, cols, profile.Count - 1, 0, false);
            return Make(v, t);
        });

        public Mesh Plane() => Cached("plane", () =>
        {
            var v = new List<Vector3> { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f) };
            return Make(v, new List<int> { 0, 2, 1, 1, 2, 3 });
        });

        /// <summary>多数の小片をまとめた1メッシュ(花びら・葉・雪)。</summary>
        public GameObject Scatter(Transform p, int count, Material m, Func<int, Vector3> position, float minSize, float maxSize, string shape = "petal")
        {
            var baseMesh = shape == "ball" ? Sphere() : Extrude(shape, 0.04f);
            var combine = new CombineInstance[count];
            for (int i = 0; i < count; i++)
                combine[i] = new CombineInstance
                {
                    mesh = baseMesh,
                    transform = Matrix4x4.TRS(position(i), Quaternion.Euler(R(-60, 60), R(-60, 60), R(0, 360)), Vector3.one * R(minSize, maxSize))
                };
            var mesh = stage.Own(new Mesh { indexFormat = IndexFormat.UInt32 });
            mesh.CombineMeshes(combine, true, true);
            return Object("scatter", p, mesh, m, Vector3.zero, null, null, false);
        }

        public Vector3 InBall(Vector3 center, Vector3 radius)
        {
            for (int i = 0; i < 16; i++)
            {
                var v = new Vector3(R(-1, 1), R(-1, 1), R(-1, 1));
                if (v.sqrMagnitude <= 1) return center + Vector3.Scale(v, radius);
            }
            return center;
        }

        /// <summary>床に落ちた花びらと空中の花びら。</summary>
        public void Tree(Transform p, Vector3 pos, float height, Color leafA, Color leafB, int leaves, string shape = "petal")
        {
            var bark = Mat(Hex("5b4136"), 0.05f, 3, Hex("3c2a23"), 3);
            var top = pos + new Vector3(R(-0.1f, 0.1f), height * 0.65f, 0);
            Rod(p, pos, top, height * 0.05f, bark);
            var tips = new List<Vector3>();
            for (int i = 0; i < 7; i++)
            {
                var from = Vector3.Lerp(pos, top, R(0.55f, 1f));
                var to = from + new Vector3(R(-0.6f, 0.6f), R(0.2f, 0.6f), R(-0.3f, 0.3f)) * height * 0.45f;
                Rod(p, from, to, height * 0.015f, bark);
                tips.Add(to);
            }
            for (int k = 0; k < 2; k++)
                Scatter(p, leaves / 2, Mat(k == 0 ? leafA : leafB, 0.05f, 0, null, 1, (k == 0 ? leafA : leafB).linear * 0.18f),
                    i => InBall(tips[i % tips.Count], new Vector3(0.3f, 0.22f, 0.25f) * height * 0.55f), 0.03f, 0.065f, shape);
        }

        public void Flower(Transform p, Vector3 pos, float height, float head, Color petal)
        {
            var stem = Mat(Hex("4f8a4a"), 0.1f);
            var top = pos + new Vector3(R(-0.03f, 0.03f), height, R(-0.03f, 0.03f));
            Rod(p, pos, top, head * 0.06f, stem);
            var mat = Mat(petal, 0.1f, 0, null, 1, petal.linear * 0.15f);
            for (int i = 0; i < 6; i++)
            {
                var rot = Quaternion.Euler(-25, i * 60, 0);
                var go = Object("petal", p, Extrude("petal", 0.06f), mat, top + rot * new Vector3(0, 0, head * 0.45f), Vector3.one * head, null, false);
                go.transform.localRotation = rot * Quaternion.Euler(90, 0, 0);
            }
            Ball(p, top + Vector3.up * head * 0.05f, Vector3.one * head * 0.3f, Mat(Hex("ffd36b"), 0.3f), false);
        }
    }
}

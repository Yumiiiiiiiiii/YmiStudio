using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ymi.PhotoStudio
{
    public sealed partial class VideoEngine
    {
        GameObject particles;
        Mesh particleMesh;
        Material particleMaterial, screenMaterial;
        Vector2? exposure;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Color> colors = new List<Color>();
        readonly List<Vector2> uvs = new List<Vector2>(), shapes = new List<Vector2>();
        readonly List<int> triangles = new List<int>();

        struct Kind
        {
            public string id;
            public int shape, count;
            public float size, fall, sway, spin;
            public Color color, color2;
        }

        static readonly Kind[] Kinds =
        {
            new Kind { id = "sakura", shape = 1, count = 500, size = 0.03f, fall = 0.28f, sway = 0.25f, spin = 1.5f, color = new Color(1, 0.72f, 0.82f, 0.95f), color2 = new Color(1, 0.9f, 0.94f, 0.95f) },
            new Kind { id = "snow", shape = 0, count = 900, size = 0.016f, fall = 0.25f, sway = 0.1f, color = new Color(1, 1, 1, 0.9f), color2 = new Color(0.9f, 0.95f, 1, 0.7f) },
            new Kind { id = "rain", shape = 2, count = 1200, size = 0.004f, fall = 4.5f, color = new Color(0.75f, 0.82f, 0.95f, 0.5f), color2 = new Color(0.9f, 0.95f, 1, 0.35f) },
            new Kind { id = "leaves", shape = 1, count = 300, size = 0.045f, fall = 0.4f, sway = 0.35f, spin = 2.5f, color = new Color(0.9f, 0.45f, 0.1f, 1), color2 = new Color(0.75f, 0.2f, 0.1f, 1) },
            new Kind { id = "sparkle", shape = 3, count = 220, size = 0.03f, fall = 0.03f, sway = 0.08f, color = new Color(1, 0.95f, 0.7f, 1), color2 = new Color(0.8f, 0.9f, 1, 1) },
            new Kind { id = "stars", shape = 3, count = 260, size = 0.09f, color = new Color(1, 1, 0.9f, 1), color2 = new Color(0.75f, 0.85f, 1, 1) },
            new Kind { id = "bubbles", shape = 4, count = 90, size = 0.06f, fall = -0.18f, sway = 0.2f, color = new Color(0.8f, 0.95f, 1, 0.8f), color2 = new Color(1, 0.85f, 1, 0.8f) },
            new Kind { id = "petals", shape = 1, count = 400, size = 0.028f, fall = 0.35f, sway = 0.3f, spin = 2, color = new Color(0.95f, 0.25f, 0.35f, 1), color2 = new Color(1, 0.55f, 0.6f, 1) },
            new Kind { id = "orbs", shape = 5, count = 70, size = 0.12f, fall = -0.05f, sway = 0.15f, color = new Color(0.8f, 0.7f, 1, 0.7f), color2 = new Color(0.6f, 0.95f, 1, 0.7f) },
            new Kind { id = "clouds", shape = 5, count = 36, size = 1.3f, color = new Color(1, 1, 1, 0.55f), color2 = new Color(0.95f, 0.96f, 1, 0.4f) },
        };

        static Material Make(string shader) => new Material(Shader.Find(shader)) { hideFlags = HideFlags.HideAndDontSave };

        /// <summary>時刻だけで位置が決まる粒。巻き戻しても同じになる。</summary>
        void UpdateParticles(Camera camera)
        {
            vertices.Clear(); colors.Clear(); uvs.Clear(); shapes.Clear(); triangles.Clear();
            var t = (float)Info.seconds;
            var right = camera.transform.right; var up = camera.transform.up;
            var forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            var side = Vector3.Cross(Vector3.up, forward);
            var center = Info.state.actors.Count > 0 ? Info.state.actors[0].position : Vector3.zero;
            center.y = 0;
            for (int kind = 0; kind < Kinds.Length; kind++)
            {
                var k = Kinds[kind];
                var amount = Info.Fx(k.id);
                if (amount <= 0) continue;
                var count = Mathf.RoundToInt(k.count * Mathf.Clamp01(amount));
                for (int i = 0; i < count; i++)
                {
                    float H(int n) => Hash(i * 31 + n, kind * 977 + 5);
                    Vector3 at;
                    var size = k.size * (0.6f + 0.8f * H(3));
                    var alpha = 1f;
                    if (k.id == "stars")   // 背景の奥に置いて瞬かせる
                    {
                        at = center + forward * (4 + H(0) * 3) + side * ((H(1) - 0.5f) * 9) + Vector3.up * (0.6f + H(2) * 3.6f);
                        alpha = 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(t * (0.6f + H(4)) + H(5) * 6.28f));
                        size *= 0.4f;
                    }
                    else if (k.id == "clouds")
                    {
                        at = center + forward * (6 + H(0) * 4) + side * (Mathf.Repeat(H(1) * 16 + t * 0.15f, 16) - 8) + Vector3.up * (2.2f + H(2) * 2.5f);
                    }
                    else
                    {
                        const float height = 3.2f;
                        var y = Mathf.Repeat(H(2) * height - t * k.fall * (0.7f + 0.6f * H(4)), height);
                        var sway = new Vector3(Mathf.Sin(t * 1.3f + H(5) * 6.28f), 0, Mathf.Cos(t * 0.9f + H(6) * 6.28f)) * k.sway;
                        var drift = Info.state.wind.sources.Count > 0
                            ? Quaternion.Euler(0, Info.state.wind.sources[0].yaw, 0) * Vector3.forward * (Info.state.wind.sources[0].strength * t * 0.3f) : Vector3.zero;
                        var x = Mathf.Repeat(H(0) * 5 + drift.x + 2.5f, 5) - 2.5f;
                        var z = Mathf.Repeat(H(1) * 4 + drift.z + 2f, 4) - 2f;
                        at = center + new Vector3(x, y, z) + sway;
                        if (k.id == "sparkle") alpha = Mathf.Clamp01(Mathf.Sin(t * (2 + H(7) * 3) + H(8) * 6.28f) * 1.5f);
                    }
                    // カメラの目の前は大きく写りすぎるので薄くする
                    var near = Vector3.Dot(at - camera.transform.position, camera.transform.forward);
                    alpha *= Mathf.InverseLerp(0.3f, 0.9f, near);
                    if (alpha <= 0.01f) continue;
                    var angle = k.spin * t * (H(9) - 0.5f) * 3 + H(10) * 6.28f * (k.spin > 0 ? 1 : 0);
                    var r = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * size;
                    var u = (up * Mathf.Cos(angle) - right * Mathf.Sin(angle)) * size * (k.shape == 2 ? 18 : 1);
                    var color = Color.Lerp(k.color, k.color2, H(11));
                    color.a *= alpha;
                    var first = vertices.Count;
                    vertices.Add(at - r - u); vertices.Add(at + r - u); vertices.Add(at + r + u); vertices.Add(at - r + u);
                    uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(0, 1));
                    for (int c = 0; c < 4; c++) { colors.Add(color.linear); shapes.Add(new Vector2(k.shape, 0)); }
                    triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 1);
                    triangles.Add(first); triangles.Add(first + 3); triangles.Add(first + 2);
                }
            }

            if (particles == null)
            {
                if (vertices.Count == 0) return;
                particles = EditorUtility.CreateGameObjectWithHideFlags("video particles", HideFlags.HideAndDontSave, typeof(MeshFilter), typeof(MeshRenderer));
                SceneManager.MoveGameObjectToScene(particles, Session.PreviewScene);
                particleMesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
                particleMaterial = Make("Hidden/YmiPhotoStudio/Particle");
                particles.GetComponent<MeshFilter>().sharedMesh = particleMesh;
                var renderer = particles.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = particleMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            particleMesh.Clear();
            particleMesh.SetVertices(vertices); particleMesh.SetColors(colors); particleMesh.SetUVs(0, uvs); particleMesh.SetUVs(1, shapes);
            particleMesh.SetTriangles(triangles, 0);
        }

        /// <summary>露出は1回だけ測って固定する(フレームごとに明るさが揺れないように)。</summary>
        void LockExposure()
        {
            if (!exposure.HasValue)
            {
                Prepare(0);
                Session.ExposureLock = null;
                Session.State.post.autoExposure = true;
                RenderTexture.ReleaseTemporary(Session.Render(320, 320, CaptureMode.Full, false));
                exposure = Session.LastExposure;
                Project.exposure = exposure.Value;
            }
            Session.ExposureLock = exposure;
        }

        RenderTexture RenderState(ShotState state, int width, int height, CaptureMode mode, bool highQuality)
        {
            Session.State = state;
            Session.MarkDirty();
            Session.GrainSeed = 17 + (float)(Math.Floor(Info.frame) % 997) * 7.31f;
            // 先に解いてカメラを決めてから、粒をカメラへ向ける
            Session.Apply(width / (float)height);
            UpdateParticles(Session.Camera);
            return Session.Render(width, height, mode, highQuality);
        }

        static RenderTexture Output(int width, int height) =>
            RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);

        RenderTexture Composite(double frame, int width, int height, CaptureMode mode, bool highQuality)
        {
            Solve(frame);
            var info = Info;
            var image = RenderState(info.state, width, height, mode, highQuality);
            if (info.previousCameraState != null)
            {
                var previous = RenderState(info.previousCameraState, width, height, mode, highQuality);
                var mixed = Output(width, height);
                screenMaterial.SetTexture("_Other", previous);
                screenMaterial.SetFloat("_T", info.transitionT);
                screenMaterial.SetFloat("_Mode", (int)info.transition);
                screenMaterial.SetFloat("_Aspect", width / (float)height);
                Graphics.Blit(image, mixed, screenMaterial, 1);
                RenderTexture.ReleaseTemporary(image);
                RenderTexture.ReleaseTemporary(previous);
                image = mixed;
            }
            return image;
        }

        /// <summary>1フレームを描く。戻り値は呼び出し側で ReleaseTemporary する。samples > 1 はモーションブラー。</summary>
        public RenderTexture RenderFrame(double frame, int width, int height, CaptureMode mode = CaptureMode.Full, bool highQuality = true, int samples = 1)
        {
            if (screenMaterial == null) screenMaterial = Make("Hidden/YmiPhotoStudio/Video");
            LockExposure();
            RenderTexture sum = null;
            for (int s = 0; s < Mathf.Max(1, samples); s++)
            {
                // シャッターは1フレームの半分(180度)
                var image = Composite(frame + 0.5 * s / Mathf.Max(1, samples), width, height, mode, highQuality);
                if (sum == null) { sum = image; continue; }
                var next = Output(width, height);
                screenMaterial.SetTexture("_Other", sum);
                screenMaterial.SetFloat("_Weight", 1f / (s + 1));
                Graphics.Blit(image, next, screenMaterial, 2);
                RenderTexture.ReleaseTemporary(sum);
                RenderTexture.ReleaseTemporary(image);
                sum = next;
            }

            var info = Info;
            screenMaterial.SetFloat("_Aspect", width / (float)height);
            screenMaterial.SetFloat("_Time2", (float)info.seconds);
            screenMaterial.SetFloat("_Letterbox", info.Fx("letterbox"));
            screenMaterial.SetFloat("_FadeBlack", info.Fx("fadeBlack"));
            screenMaterial.SetFloat("_FadeWhite", info.Fx("fadeWhite"));
            screenMaterial.SetFloat("_Flash", info.Fx("flash"));
            screenMaterial.SetFloat("_Leak", info.Fx("lightLeak"));
            screenMaterial.SetFloat("_Flare", info.Fx("flare"));
            var result = Output(width, height);
            Graphics.Blit(sum, result, screenMaterial, 0);
            RenderTexture.ReleaseTemporary(sum);
            return result;
        }

        void DisposeEffects()
        {
            if (particles != null) UnityEngine.Object.DestroyImmediate(particles);
            if (particleMesh != null) UnityEngine.Object.DestroyImmediate(particleMesh);
            if (particleMaterial != null) UnityEngine.Object.DestroyImmediate(particleMaterial);
            if (screenMaterial != null) UnityEngine.Object.DestroyImmediate(screenMaterial);
            particles = null; particleMesh = null;
        }
    }
}

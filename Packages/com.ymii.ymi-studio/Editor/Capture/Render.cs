using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ymi.PhotoStudio
{
    public sealed class RenderInfo { public int width, height, supersample, msaa; }

    public sealed partial class StudioSession
    {
        public const int MaxSize = 8192;
        public RenderInfo LastRender { get; private set; }

        /// <summary>描画して sRGB の RenderTexture を返す。呼び出し側が ReleaseTemporary する。</summary>
        public RenderTexture Render(int width, int height, CaptureMode mode = CaptureMode.Full, bool highQuality = true)
        {
            width = Mathf.Clamp(width, 16, MaxSize);
            height = Mathf.Clamp(height, 16, MaxSize);
            Apply(width / (float)height);

            var def = BackgroundLibrary.Get(State.background.id);
            if (mode == CaptureMode.Full && def.transparent) mode = CaptureMode.Transparent;

            // VRAM節約のため大きいサイズではSS倍率を下げる
            var large = (long)width * height > 9_000_000;
            var ss = highQuality && !large && Mathf.Max(width, height) <= 4096 ? 2 : 1;
            var msaa = !highQuality || ss == 2 || large ? 4 : 8;
            LastRender = new RenderInfo { width = width, height = height, supersample = ss, msaa = msaa };

            var asyncCompile = ShaderUtil.allowAsyncCompilation;
            var shadowDistance = QualitySettings.shadowDistance;
            var cascades = QualitySettings.shadowCascades;
            var backgroundCasting = new List<(Renderer, ShadowCastingMode)>();
            var overridden = false;
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                QualitySettings.shadowDistance = State.shadow.distance > 0 ? State.shadow.distance : Vector3.Distance(Camera.transform.position, CameraTarget) + 6f;
                if (State.shadow.cascades > 0) QualitySettings.shadowCascades = State.shadow.cascades == 1 ? 0 : State.shadow.cascades;
                if (!ShowOriginalLook)
                {
                    var looks = new HashSet<string>(State.actors.SelectMany((a, i) => a.parts.Where(p => p.castOff).Select(p => i + "|" + p.part)));
                    if (looks.Count > 0)
                        {
                        globalOff = p => looks.Contains(parts.FindIndex(l => l.Contains(p)) + "|" + p.id);
                        castRestore = SuppressCasters(globalOff);
                    }
                    if (State.shadow.backgroundNoCast && backgroundRoot != null)
                        foreach (var r in backgroundRoot.GetComponentsInChildren<Renderer>())
                        {
                            backgroundCasting.Add((r, r.shadowCastingMode));
                            r.shadowCastingMode = ShadowCastingMode.Off;
                        }
                }
                overridden = Unsupported.SetOverrideLightingSettings(stage.Scene);
                if (!overridden) throw new InvalidOperationException("撮影用のライティング設定を分離できませんでした。");
                RenderSettings.fog = false;
                RenderSettings.skybox = null;
                RenderSettings.ambientMode = AmbientMode.Custom;
                RenderSettings.ambientProbe = Ambient();
                RenderSettings.ambientIntensity = 1;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.reflectionIntensity = 0.25f;
                paleness = 0;
                if (ExposureLock.HasValue) { exposureScale = ExposureLock.Value.x; paleness = ExposureLock.Value.y; }
                else exposureScale = State.post.autoExposure ? MeasureExposure() : 1f;
                LastExposure = new Vector2(exposureScale, paleness);

                return mode == CaptureMode.Transparent || mode == CaptureMode.AvatarOnly || mode == CaptureMode.ShadowOnly
                    ? RenderAlpha(width, height, ss, msaa, mode)
                    : RenderOpaque(width, height, ss, msaa, mode);
            }
            finally
            {
                if (overridden) Unsupported.RestoreOverrideLightingSettings();
                QualitySettings.shadowDistance = shadowDistance;
                QualitySettings.shadowCascades = cascades;
                castRestore?.Invoke();
                castRestore = null;
                globalOff = null;
                foreach (var (r, mode_) in backgroundCasting) if (r != null) r.shadowCastingMode = mode_;
                ShaderUtil.allowAsyncCompilation = asyncCompile;
            }
        }

        static RenderTexture Temp(int w, int h, int depth = 0, RenderTextureFormat format = RenderTextureFormat.ARGBHalf, int msaa = 1)
        {
            var rt = RenderTexture.GetTemporary(w, h, depth, format, RenderTextureReadWrite.Linear, msaa);
            rt.filterMode = FilterMode.Bilinear;
            rt.wrapMode = TextureWrapMode.Clamp;
            return rt;
        }

        RenderTexture Scene(int w, int h, int msaa, Color clear, RenderTexture depthOut)
        {
            var target = Temp(w, h, 24, RenderTextureFormat.ARGBHalf, msaa);
            var previous = Camera.backgroundColor;
            CommandBuffer cb = null;
            try
            {
                Camera.backgroundColor = clear;
                Camera.targetTexture = target;
                Camera.depthTextureMode = depthOut != null ? DepthTextureMode.Depth : DepthTextureMode.None;
                if (depthOut != null)
                {
                    cb = new CommandBuffer { name = "YPS depth" };
                    cb.Blit(Texture2D.blackTexture, depthOut, post, 0);
                    DrawActorDepth(cb, depthOut);
                    Camera.AddCommandBuffer(CameraEvent.AfterEverything, cb);
                }
                Camera.Render();
            }
            finally
            {
                if (cb != null) { Camera.RemoveCommandBuffer(CameraEvent.AfterEverything, cb); cb.Release(); }
                Camera.targetTexture = null;
                Camera.backgroundColor = previous;
            }
            return target;
        }

        Material actorDepth;

        void DrawActorDepth(CommandBuffer cb, RenderTexture target)
        {
            if (actorDepth == null) actorDepth = stage.Own(new Material(Shader.Find("Hidden/YmiPhotoStudio/ActorDepth")));
            cb.SetRenderTarget(target);
            cb.SetViewProjectionMatrices(Camera.worldToCameraMatrix, Camera.projectionMatrix);
            foreach (var renderer in Rigs.SelectMany(r => r.Root.GetComponentsInChildren<Renderer>()))
            {
                if (!renderer.enabled || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly || !(renderer is SkinnedMeshRenderer || renderer is MeshRenderer)) continue;
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var m = materials[i];
                    if (m == null) continue;
                    var texture = m.HasProperty("_MainTex") ? m.mainTexture : null;
                    // 不透明の材質はアルファを形に使わないので、切り抜き・半透明だけ抜く
                    var cutout = m.renderQueue >= (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                    cb.SetGlobalTexture("_YpsDepthTex", texture != null ? texture : (Texture)Texture2D.whiteTexture);
                    cb.SetGlobalVector("_YpsDepthST", texture != null ? new Vector4(m.mainTextureScale.x, m.mainTextureScale.y, m.mainTextureOffset.x, m.mainTextureOffset.y) : new Vector4(1, 1, 0, 0));
                    // 見えない面(色のアルファ0など)は深度に描かない。切り抜きは材質のしきい値に合わせる
                    var alpha = cutout && m.HasProperty("_Color") ? m.GetColor("_Color").a : 1f;
                    var threshold = m.renderQueue < (int)UnityEngine.Rendering.RenderQueue.Transparent && m.HasProperty("_Cutoff") ? m.GetFloat("_Cutoff") : 0.5f;
                    cb.SetGlobalFloat("_YpsDepthAlpha", alpha);
                    cb.SetGlobalFloat("_YpsDepthCutoff", cutout ? threshold : -1f);
                    cb.DrawRenderer(renderer, actorDepth, i, 0);
                }
            }
        }

        RenderTexture RenderOpaque(int w, int h, int ss, int msaa, CaptureMode mode)
        {
            var post_ = State.post;
            var occlusion = !ShowOriginalLook && mode != CaptureMode.BackgroundOnly && (State.shadow.ao > 0 || State.shadow.contact > 0);
            var needDepth = post_.dof > 0.001f || post_.fog > 0.001f || occlusion;
            var depth = needDepth ? Temp(w, h, 0, RenderTextureFormat.RFloat) : null;
            if (depth != null) depth.filterMode = FilterMode.Point;

            if (mode == CaptureMode.BackgroundOnly) SetActorsVisible(false);
            RenderTexture scene;
            try
            {
                scene = Scene(w * ss, h * ss, msaa, Color.black, depth);
                var resolved = Temp(w * ss, h * ss);
                Graphics.Blit(scene, resolved);
                RenderTexture.ReleaseTemporary(scene);
                scene = mode == CaptureMode.BackgroundOnly ? resolved : FaceLight(Layered(resolved, w * ss, h * ss, msaa, Color.black), w * ss, h * ss);
            }
            finally { if (mode == CaptureMode.BackgroundOnly) SetActorsVisible(true); }

            var color = Temp(w, h);
            Graphics.Blit(scene, color);
            RenderTexture.ReleaseTemporary(scene);
            if (occlusion && depth != null && !Camera.orthographic) color = Occlusion(color, depth, w / (float)h);

            post.SetFloat("_Aspect", w / (float)h);
            post.SetTexture("_DofDepth", depth != null ? (Texture)depth : Texture2D.blackTexture);
            var focusPoint = DuoSolver.FocusPoint(Rigs, State.focusActor, CameraTarget);
            var focus = Vector3.Dot(focusPoint - Camera.transform.position, Camera.transform.forward) - 0.04f + post_.focusOffset;
            post.SetFloat("_Focus", Mathf.Max(0.1f, focus));

            if (post_.dof > 0.001f && depth != null && !Camera.orthographic)
            {
                post.SetFloat("_DofAmount", post_.dof * Mathf.Clamp(State.camera.focalLength / 85f, 0.5f, 1.4f));
                var blurred = Temp(w, h);
                Graphics.Blit(color, blurred, post, 1);
                RenderTexture.ReleaseTemporary(color);
                color = blurred;
            }

            var result = Final(color, w, h, post_, true);
            RenderTexture.ReleaseTemporary(color);
            if (depth != null) RenderTexture.ReleaseTemporary(depth);
            return result;
        }

        RenderTexture Final(RenderTexture color, int w, int h, PostState s, bool screenEffects)
        {
            RenderTexture bloom = null;
            if (screenEffects && (s.bloom > 0.001f))
            {
                post.SetFloat("_Threshold", GammaToLinear(s.bloomThreshold));
                var chain = new RenderTexture[5];
                var size = new Vector2Int(Mathf.Max(8, Mathf.RoundToInt(540f * w / h)), 540);
                chain[0] = Temp(size.x, size.y);
                Graphics.Blit(color, chain[0], post, 2);
                for (int i = 1; i < chain.Length; i++)
                {
                    chain[i] = Temp(Mathf.Max(1, size.x >> i), Mathf.Max(1, size.y >> i));
                    Graphics.Blit(chain[i - 1], chain[i], post, 3);
                }
                for (int i = chain.Length - 1; i > 0; i--)
                {
                    Graphics.Blit(chain[i], chain[i - 1], post, 4);
                    RenderTexture.ReleaseTemporary(chain[i]);
                }
                bloom = chain[0];
            }

            post.SetTexture("_BloomTex", bloom != null ? (Texture)bloom : Texture2D.blackTexture);
            post.SetFloat("_Aspect", w / (float)h);
            post.SetFloat("_Exposure", s.exposure + Mathf.Log(exposureScale, 2) - 0.5f * paleness);
            post.SetFloat("_Contrast", s.contrast * (1 + 0.26f * paleness));
            post.SetFloat("_Saturation", s.saturation * (1 + 0.24f * paleness));
            post.SetFloat("_Temperature", s.temperature);
            post.SetFloat("_Tint", s.tint);
            post.SetColor("_Lift", s.lift);
            post.SetVector("_Gain", s.gain);
            post.SetFloat("_Bloom", screenEffects ? s.bloom * 0.6f : 0);
            post.SetFloat("_Vignette", screenEffects ? s.vignette : 0);
            post.SetFloat("_Grain", screenEffects ? s.grain : 0);
            post.SetFloat("_Chromatic", screenEffects ? s.chromatic : 0);
            post.SetFloat("_Softness", screenEffects ? s.softness : 0);
            post.SetFloat("_Distortion", screenEffects ? s.distortion : 0);
            post.SetFloat("_Fog", screenEffects ? s.fog : 0);
            post.SetColor("_FogColor", s.fogColor);
            post.SetFloat("_Sharpen", screenEffects ? s.sharpen : 0);
            post.SetFloat("_Tonemap", s.tonemap);
            post.SetFloat("_Fade", s.fade);
            post.SetFloat("_Seed", GrainSeed);

            var output = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(color, output, post, 5);
            if (bloom != null) RenderTexture.ReleaseTemporary(bloom);
            return output;
        }

        static float GammaToLinear(float v) => Mathf.GammaToLinearSpace(v);

        /// <summary>動画では露出を固定する(x=倍率, y=淡さ)。</summary>
        public Vector2? ExposureLock;
        public Vector2 LastExposure { get; private set; } = new Vector2(1, 0);
        public float GrainSeed = 17;

        float exposureScale = 1f;
        float paleness;                             // 淡い色のアバターほど 1 に近づく
        public float LastMedian { get; private set; }

        /// <summary>アバターだけを小さく描画し、明部が飽和しない露出倍率を返す(下げる方向のみ)。</summary>
        float MeasureExposure()
        {
            if (Rigs.Count == 0 || backgroundRoot == null) return 1f;
            const int height = 160;
            var width = Mathf.Clamp(Mathf.RoundToInt(height * Camera.aspect), 32, 512);
            RenderTexture target = null;
            Texture2D read = null;
            var previous = RenderTexture.active;
            try
            {
                backgroundRoot.gameObject.SetActive(false);
                if (propRoot != null) propRoot.gameObject.SetActive(false);
                // 背景を負の値で塗り、アバターの画素だけを集計する
                target = Scene(width, height, 1, new Color(-1, -1, -1, 0), null);
                RenderTexture.active = target;
                read = new Texture2D(width, height, TextureFormat.RGBAFloat, false, true);
                read.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                var values = read.GetPixels().Where(c => c.r >= 0).Select(c => Mathf.Max(c.r, Mathf.Max(c.g, c.b))).OrderBy(v => v).ToArray();
                if (values.Length < 64) return 1f;
                var bright = values[(int)(values.Length * 0.93f)];
                LastMedian = values[values.Length / 2];
                paleness = Mathf.InverseLerp(0.45f, 0.8f, LastMedian);
                return Mathf.Clamp(0.8f / Mathf.Max(0.01f, bright), 0.64f, 1f);
            }
            finally
            {
                backgroundRoot.gameObject.SetActive(true);
                if (propRoot != null) propRoot.gameObject.SetActive(true);
                RenderTexture.active = previous;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                if (read != null) UnityEngine.Object.DestroyImmediate(read);
            }
        }

        void SetActorsVisible(bool visible)
        {
            foreach (var rig in Rigs) rig.Root.SetActive(visible);
            if (propRoot != null) propRoot.gameObject.SetActive(visible);
        }

        bool shadowOnlyPass;

        RenderTexture RenderAlpha(int w, int h, int ss, int msaa, CaptureMode mode)
        {
            var shadowOnly = mode == CaptureMode.ShadowOnly;
            shadowOnlyPass = shadowOnly;
            var renderers = Rigs.SelectMany(r => r.Root.GetComponentsInChildren<Renderer>(true))
                .Concat(propRoot != null ? propRoot.GetComponentsInChildren<Renderer>(true) : new Renderer[0]).ToArray();
            var casting = renderers.Select(r => r.shadowCastingMode).ToArray();
            var enabled = renderers.Select(r => r.enabled).ToArray();
            GameObject plane = null;
            RenderTexture resolvedBlack = null, resolvedWhite = null, premultiplied = null, small = null, straight = null;
            try
            {
                backgroundRoot.gameObject.SetActive(false);
                if (mode == CaptureMode.AvatarOnly && propRoot != null) propRoot.gameObject.SetActive(false);
                if (shadowOnly)
                {
                    foreach (var r in renderers)
                        if (r.shadowCastingMode == ShadowCastingMode.Off) r.enabled = false;
                        else r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                    plane = builder.Object("shadowOnly", null, builder.Plane(), catcher, Vector3.zero, Vector3.one * 8, null, false);
                    catcher.SetFloat("_Strength", 0.7f);
                }
                // 黒を解像してから白を描き、大きいバッファを同時に持たない
                resolvedBlack = Resolved(w * ss, h * ss, msaa, new Color(0, 0, 0, 0));
                resolvedWhite = Resolved(w * ss, h * ss, msaa, Color.white);

                if (!shadowOnly && !ShowOriginalLook && HasFaceLight && Rigs.Count > 0)
                {
                    var plain = Temp(w * ss, h * ss);
                    Graphics.Blit(resolvedBlack, plain);
                    resolvedBlack = FaceLight(resolvedBlack, w * ss, h * ss);
                    var rebuilt = Temp(w * ss, h * ss);
                    composite.SetTexture("_Other", plain);
                    composite.SetTexture("_Depth", resolvedWhite);
                    Graphics.Blit(resolvedBlack, rebuilt, composite, 3);
                    RenderTexture.ReleaseTemporary(plain);
                    RenderTexture.ReleaseTemporary(resolvedWhite);
                    resolvedWhite = rebuilt;
                }
                premultiplied = Temp(w * ss, h * ss);
                alpha.SetTexture("_WhiteTex", resolvedWhite);
                Graphics.Blit(resolvedBlack, premultiplied, alpha, 0);
                // 乗算済みのまま縮小してからαで割る(縁に黒/白が出ない)
                small = Temp(w, h);
                Graphics.Blit(premultiplied, small);
                straight = Temp(w, h);
                Graphics.Blit(small, straight, alpha, 1);
                return Final(straight, w, h, State.post, false);
            }
            finally
            {
                backgroundRoot.gameObject.SetActive(true);
                if (propRoot != null) propRoot.gameObject.SetActive(true);
                for (int i = 0; i < renderers.Length; i++) if (renderers[i] != null) { renderers[i].shadowCastingMode = casting[i]; renderers[i].enabled = enabled[i]; }
                if (plane != null) UnityEngine.Object.DestroyImmediate(plane);
                foreach (var rt in new[] { resolvedBlack, resolvedWhite, premultiplied, small, straight })
                    if (rt != null) RenderTexture.ReleaseTemporary(rt);
            }
        }

        RenderTexture Resolved(int w, int h, int msaa, Color clear)
        {
            var resolved = Resolved1(w, h, msaa, clear);
            // 影だけの書き出しは、代理や合成を挟まない
            return shadowOnlyPass ? resolved : Layered(resolved, w, h, msaa, clear);
        }

        public Texture2D Capture(int width, int height, CaptureMode mode = CaptureMode.Full)
        {
            var rt = Render(width, height, mode);
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                return tex;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>PNG / JPEG / EXR(拡張子で判定)に保存する。</summary>
        public string Save(string path, int width, int height, CaptureMode mode = CaptureMode.Full, int jpgQuality = 95)
        {
            var tex = Capture(width, height, mode);
            try
            {
                var ext = Path.GetExtension(path).ToLowerInvariant();
                byte[] bytes;
                if (ext == ".jpg" || ext == ".jpeg") bytes = tex.EncodeToJPG(jpgQuality);
                else if (ext == ".exr")
                {
                    var linear = new Texture2D(tex.width, tex.height, TextureFormat.RGBAFloat, false, true);
                    linear.SetPixels(tex.GetPixels().Select(c => c.linear).ToArray());
                    bytes = linear.EncodeToEXR(Texture2D.EXRFlags.CompressZIP);
                    UnityEngine.Object.DestroyImmediate(linear);
                }
                else bytes = tex.EncodeToPNG();
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                File.WriteAllBytes(path, bytes);
                return path;
            }
            finally { UnityEngine.Object.DestroyImmediate(tex); }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>
    /// PMX/PMDをアバターを介さずに表示する。専用のPreview Sceneに作り、シーンやアセットは変えない。
    /// 剛体のあるモデルは独自の物理演算(Sim/)で動かす。
    /// </summary>
    public sealed class MmdViewer : IDisposable
    {
        public const int MaxImageSize = 4096;
        const float Scale = MmdCamera.DefaultScale;
        static readonly Color DefaultLight = new Color(154f / 255f, 154f / 255f, 154f / 255f, 1);
        static readonly Vector3 DefaultLightDirection = new Vector3(-0.5f, -1f, 0.5f);

        public MmdModel Model { get; private set; }
        public MmdSkeleton Skeleton { get; private set; }
        public VmdMotion Motion = new VmdMotion(), Face, CameraMotion, LightMotion;
        public readonly List<string> Warnings = new List<string>();
        /// <summary>カメラVMDが無いときの見る向き(度)と距離の倍率。</summary>
        public float Yaw, Pitch, Zoom = 1;
        public Color Background = new Color(1, 1, 1, 1);

        Stage stage;
        Camera camera;
        SkinnedMeshRenderer renderer;
        Mesh mesh;
        Transform[] bones;
        Material[] materials, edges;
        Vector2[] baseUv, uv;
        Texture2D white;
        int[] shape;                        // モーフ番号 → BlendShape番号
        float[] direct, weight;
        Bounds bounds;
        bool uvMoved;
        int[] soft = Array.Empty<int>();    // SDEF/QDEFの頂点。CPUで変形して固定ボーンに載せる
        Vector3[] restPositions, restNormals, positions, normals, morphed;

        public static MmdViewer Open(string path)
        {
            var viewer = new MmdViewer();
            try { viewer.Load(MmdModel.Read(path), Path.GetDirectoryName(Path.GetFullPath(path))); }
            catch { viewer.Dispose(); throw; }
            return viewer;
        }

        public bool Alive => stage != null && stage.Alive;

        public void Dispose()
        {
            stage?.Dispose();
            stage = null;
        }

        /// <summary>キーの最後のフレーム。</summary>
        public int LastFrame => Math.Max(Math.Max(Motion.lastFrame, Face?.lastFrame ?? 0), Math.Max(CameraMotion?.lastFrame ?? 0, LightMotion?.lastFrame ?? 0));

        public SkinnedMeshRenderer Renderer => renderer;

        void Load(MmdModel model, string folder)
        {
            Validate(model);
            Model = model;
            Skeleton = model.BuildSkeleton();
            Warnings.AddRange(model.warnings);
            stage = new Stage();

            var root = stage.NewObject("MMD Model");
            var count = Math.Max(1, model.bones.Count);
            soft = Enumerable.Range(0, model.vertices.Count).Where(i => model.vertices[i].deform >= 3).ToArray();
            bones = new Transform[count];
            var bind = new Matrix4x4[count];
            for (int i = 0; i < count; i++)
            {
                var rest = i < model.bones.Count ? Convert(model.bones[i].position) : Vector3.zero;
                bones[i] = stage.NewObject("b" + i, root.transform).transform;
                bones[i].localPosition = rest;
                bind[i] = Matrix4x4.Translate(-rest);
            }

            // CPUで変形した頂点は、動かない固定ボーンに載せて二重に変形しないようにする
            if (soft.Length > 0)
            {
                bones = bones.Append(stage.NewObject("fixed", root.transform).transform).ToArray();
                bind = bind.Append(Matrix4x4.identity).ToArray();
            }
            BuildMesh(model, bind);
            BuildMaterials(model, folder);

            var body = stage.NewObject("Mesh", root.transform);
            renderer = body.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.bones = bones;
            renderer.rootBone = root.transform;
            renderer.sharedMaterials = materials.Concat(edges.Where(m => m != null)).ToArray();
            renderer.quality = SkinQuality.Bone4;
            renderer.updateWhenOffscreen = true;
            renderer.forceMatrixRecalculationPerRender = true;
            renderer.skinnedMotionVectors = false;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

            var eye = stage.NewObject("MMD Camera");
            camera = eye.AddComponent<Camera>();
            camera.enabled = false;
            camera.scene = stage.Scene;
            camera.cameraType = CameraType.Preview;
            camera.clearFlags = CameraClearFlags.Nothing;
            camera.renderingPath = RenderingPath.Forward;
            camera.allowHDR = false;
            camera.useOcclusionCulling = false;
        }

        static Vector3 Convert(Vector3 mmd) => MmdRetarget.Convert(mmd) * Scale;

        static void Validate(MmdModel m)
        {
            if (m.vertices.Count == 0 || m.indices.Count == 0 || m.materials.Count == 0) throw new InvalidDataException("表示できる形がありません。");
            foreach (var i in m.indices)
                if (i < 0 || i >= m.vertices.Count) throw new InvalidDataException("モデルが壊れています(頂点番号が範囲外です)。");
            long total = 0;
            foreach (var material in m.materials)
            {
                if (material.indexCount < 0 || material.indexCount % 3 != 0) throw new InvalidDataException("モデルが壊れています(材質の面数が不正です)。");
                total += material.indexCount;
            }
            if (total != m.indices.Count) throw new InvalidDataException("モデルが壊れています(材質の面数の合計が合いません)。");
        }

        void BuildMesh(MmdModel model, Matrix4x4[] bind)
        {
            var n = model.vertices.Count;
            var positions = new Vector3[n];
            var normals = new Vector3[n];
            var edge = new Vector2[n];
            var weights = new BoneWeight[n];
            baseUv = new Vector2[n];
            var index = new int[4];
            var amount = new float[4];
            for (int i = 0; i < n; i++)
            {
                var v = model.vertices[i];
                positions[i] = Convert(v.position);
                normals[i] = MmdRetarget.Convert(v.normal);
                baseUv[i] = new Vector2(v.uv.x, 1 - v.uv.y);      // PMXは左上が原点
                edge[i] = new Vector2(v.edgeScale, 0);
                float sum = 0;
                for (int k = 0; k < 4; k++)
                {
                    var valid = v.bones[k] >= 0 && v.bones[k] < bind.Length && v.weights[k] > 0;
                    index[k] = valid ? v.bones[k] : 0;
                    amount[k] = valid ? v.weights[k] : 0;
                    sum += amount[k];
                }
                if (v.deform >= 3) { index[0] = bind.Length - 1; amount[0] = 1; amount[1] = amount[2] = amount[3] = 0; sum = 1; }
                if (sum <= 1e-5f) { amount[0] = 1; sum = 1; }
                weights[i] = new BoneWeight
                {
                    boneIndex0 = index[0], boneIndex1 = index[1], boneIndex2 = index[2], boneIndex3 = index[3],
                    weight0 = amount[0] / sum, weight1 = amount[1] / sum, weight2 = amount[2] / sum, weight3 = amount[3] / sum,
                };
            }
            uv = (Vector2[])baseUv.Clone();

            mesh = stage.Own(new Mesh { name = "MMD Mesh", indexFormat = IndexFormat.UInt32 });
            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.uv = baseUv;
            mesh.uv2 = edge;
            mesh.boneWeights = weights;
            mesh.bindposes = bind;
            if (soft.Length > 0)
            {
                restPositions = (Vector3[])positions.Clone(); restNormals = (Vector3[])normals.Clone();
                this.positions = positions; this.normals = normals;
                morphed = new Vector3[n];
                mesh.MarkDynamic();
            }

            // 輪郭線のある材質は、同じ面を後ろの番号のサブメッシュにも入れて後から描く
            var parts = new List<(int start, int count)>();
            var start = 0;
            foreach (var material in model.materials) { parts.Add((start, material.indexCount)); start += material.indexCount; }
            parts.AddRange(parts.Where((p, i) => model.materials[i].edge && model.materials[i].edgeSize > 0).ToArray());
            var indices = model.indices.ToArray();
            mesh.subMeshCount = parts.Count;
            for (int i = 0; i < parts.Count; i++) mesh.SetTriangles(indices, parts[i].start, parts[i].count, i, false);
            mesh.RecalculateBounds();
            bounds = mesh.bounds;
            BuildShapes(model, n);
        }

        void BuildShapes(MmdModel model, int vertexCount)
        {
            shape = new int[model.morphs.Count];
            direct = new float[model.morphs.Count];
            weight = new float[model.morphs.Count];
            var delta = new Vector3[vertexCount];
            for (int i = 0; i < model.morphs.Count; i++)
            {
                shape[i] = -1;
                var morph = model.morphs[i];
                if (morph.type == MmdModel.MorphType.Flip) Warnings.Add($"{morph.name}: フリップモーフには対応していません。");
                if (morph.type == MmdModel.MorphType.Impulse) Warnings.Add($"{morph.name}: インパルスモーフには対応していません。");
                if (morph.type == MmdModel.MorphType.Group && morph.group.Any(g => g.morph >= 0 && g.morph < model.morphs.Count && model.morphs[g.morph].type == MmdModel.MorphType.Group))
                    Warnings.Add($"{morph.name}: 入れ子のグループモーフは展開しません。");
                if (morph.type != MmdModel.MorphType.Vertex) continue;
                foreach (var o in morph.vertices)
                    if (o.vertex >= 0 && o.vertex < vertexCount && model.vertices[o.vertex].deform < 3) delta[o.vertex] += Convert(o.offset);
                shape[i] = mesh.blendShapeCount;
                mesh.AddBlendShapeFrame("m" + i, 100, delta, null, null);
                foreach (var o in morph.vertices)
                    if (o.vertex >= 0 && o.vertex < vertexCount) delta[o.vertex] = Vector3.zero;
            }
            if (mesh.blendShapeCount > 0 && PlayerSettings.legacyClampBlendShapeWeights) Warnings.Add("BlendShapeの値を0〜100に制限する設定が有効なため、範囲外の表情は再現されません。");
        }

        void BuildMaterials(MmdModel model, string folder)
        {
            var body = Shader.Find("Hidden/YmiPhotoStudio/MmdModel");
            var line = Shader.Find("Hidden/YmiPhotoStudio/MmdEdge");
            if (body == null || line == null) throw new InvalidOperationException("MMD表示用のシェーダーが見つかりません。");
            white = Solid(Color.white, Color.white);
            var cache = new Dictionary<string, Texture2D>();
            var missing = new HashSet<string>();

            Texture2D Get(string name, bool clamp)
            {
                if (string.IsNullOrEmpty(name)) return null;
                var key = name + (clamp ? "|c" : "");
                if (cache.TryGetValue(key, out var found)) return found;
                Texture2D texture = null;
                try
                {
                    var path = MmdImage.Resolve(folder, name);
                    if (path != null) texture = stage.Own(MmdImage.Load(path));
                }
                // 1枚が読めなくてもモデルは表示する(長すぎるパスなども含む)
                catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException) { }
                if (texture == null) missing.Add(name);
                else texture.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                return cache[key] = texture;
            }

            materials = new Material[model.materials.Count];
            edges = new Material[model.materials.Count];
            var main = new Texture2D[model.materials.Count];
            var queue = 2000;
            for (int i = 0; i < materials.Length; i++)
            {
                var source = model.materials[i];
                var m = materials[i] = stage.Own(new Material(body) { name = source.name });
                m.SetTexture("_MainTex", main[i] = Get(source.texture, false) ?? white);
                var sphere = source.sphereMode == 1 || source.sphereMode == 2 ? Get(source.sphere, true) : null;
                m.SetTexture("_SphereTex", sphere ?? white);
                m.SetFloat("_SphereMode", sphere != null ? source.sphereMode : 0);
                var toon = source.sharedToon >= 0 ? SharedToon(source.sharedToon, cache) : Get(source.toon, true);
                m.SetTexture("_ToonTex", toon ?? white);
                m.SetFloat("_Cull", (float)(source.doubleSided ? CullMode.Off : CullMode.Back));
                m.renderQueue = queue + i;
            }
            for (int i = 0; i < materials.Length; i++)
            {
                var source = model.materials[i];
                if (!source.edge || source.edgeSize <= 0) continue;
                var m = edges[i] = stage.Own(new Material(line) { name = source.name + " edge" });
                m.SetTexture("_MainTex", main[i]);
                m.renderQueue = queue + materials.Length + i;
            }
            if (missing.Count > 0)
                Warnings.Add($"読めないテクスチャが{missing.Count}個あります(白で表示): " + string.Join(", ", missing.Take(5)));
        }

        Texture2D Solid(Color shade, Color lit)
        {
            var t = stage.Own(new Texture2D(1, 2, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point });
            t.SetPixels(new[] { shade, lit });      // 下が陰、上が光の当たる側
            t.Apply(false);
            return t;
        }

        /// <summary>MMD付属の toon01〜10 は配布できないので、近い色の2段階を自作する。</summary>
        Texture2D SharedToon(int number, Dictionary<string, Texture2D> cache)
        {
            var key = "shared" + number;
            if (cache.TryGetValue(key, out var found)) return found;
            Color32[] shades =
            {
                new Color32(205, 205, 205, 255), new Color32(245, 225, 225, 255), new Color32(154, 154, 154, 255),
                new Color32(248, 239, 235, 255), new Color32(255, 232, 223, 255), new Color32(255, 230, 190, 255),
                new Color32(240, 240, 240, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 255),
            };
            return cache[key] = Solid(number >= 0 && number < shades.Length ? (Color)shades[number] : Color.white, Color.white);
        }

        // ---- 姿勢 ----

        float MorphWeight(VmdMotion motion, MmdModel.Morph morph, float frame)
        {
            if (motion == null) return 0;
            return motion.morphs.TryGetValue(morph.name, out var keys) || motion.morphs.TryGetValue(morph.vmdName ?? morph.name, out keys)
                ? MmdCurve.Morph(keys, frame) : 0;
        }

        bool HasMorph(VmdMotion motion, MmdModel.Morph morph) =>
            motion != null && (motion.morphs.ContainsKey(morph.name) || motion.morphs.ContainsKey(morph.vmdName ?? morph.name));

        /// <summary>frame(30fps)の姿勢・表情にする。overrides は名前で指定する表情の値。</summary>
        /// <summary>剛体があるモデルで物理演算を使う。</summary>
        public bool Physics = true;
        public MmdSimSettings SimSettings = MmdSimSettings.Preset(0);
        public bool PhysicsActive => Physics && Model.rigidBodies.Count > 0;
        /// <summary>長い計算の進み具合を受け取る。false を返すと中断する。</summary>
        public Func<float, bool> Progress;
        /// <summary>時点ごとと慣らしの途中で確かめる。true を返すと計算をやめる。</summary>
        public Func<bool> Cancel;
        MmdPhysics physics;
        /// <summary>直前の Pose で物理の結果を反映したか。</summary>
        public bool PhysicsApplied { get; private set; }
        VmdMotion simulatedMotion, simulatedFace;

        /// <summary>指定フレームのモーフの強さを weight に入れ、ボーンモーフのずれを返す。</summary>
        (Vector3 move, Quaternion turn)[] Morphs(float frame, IDictionary<string, float> overrides)
        {
            var morphs = Model.morphs;
            for (int i = 0; i < morphs.Count; i++)
            {
                direct[i] = MorphWeight(HasMorph(Face, morphs[i]) ? Face : Motion, morphs[i], frame);
                if (overrides != null && overrides.TryGetValue(morphs[i].name, out var value)) direct[i] = value;
                weight[i] = direct[i];
            }
            for (int i = 0; i < morphs.Count; i++)
            {
                if (morphs[i].type != MmdModel.MorphType.Group || direct[i] == 0) continue;
                foreach (var g in morphs[i].group)
                    if (g.morph >= 0 && g.morph < morphs.Count && morphs[g.morph].type != MmdModel.MorphType.Group)
                        weight[g.morph] += direct[i] * g.ratio;
            }

            var offsets = new (Vector3 move, Quaternion turn)[Skeleton.bones.Count];
            for (int i = 0; i < offsets.Length; i++) offsets[i] = (Vector3.zero, Quaternion.identity);
            for (int i = 0; i < morphs.Count; i++)
            {
                if (morphs[i].type != MmdModel.MorphType.Bone || weight[i] == 0) continue;
                foreach (var b in morphs[i].bones)
                {
                    if (b.bone < 0 || b.bone >= offsets.Length) continue;
                    offsets[b.bone].move += b.move * weight[i];
                    offsets[b.bone].turn = offsets[b.bone].turn * Quaternion.SlerpUnclamped(Quaternion.identity, b.turn, weight[i]);
                }
            }
            return offsets;
        }

        public void Pose(float frame, IDictionary<string, float> overrides = null)
        {
            IBoneDriver driver = null;
            PhysicsApplied = false;
            if (PhysicsActive)
            {
                if (physics == null || simulatedMotion != Motion || simulatedFace != Face || !physics.Settings.Equals(SimSettings))
                {
                    if (physics == null) physics = new MmdPhysics(Model, Skeleton);
                    physics.Invalidate();
                    physics.Settings = SimSettings;
                    simulatedMotion = Motion;
                    simulatedFace = Face;
                }
                // 物理の計算には overrides(一時的な表情の指定)を使わない
                var tick = Mathf.CeilToInt(Mathf.Max(0, frame) * MmdPhysics.TicksPerFrame);
                var ready = physics.Prepare(tick, (t, d) =>
                {
                    var f = t / (float)MmdPhysics.TicksPerFrame;
                    return MmdPose.Evaluate(Skeleton, Motion, f, false, 3, Morphs(f, null), d);
                }, Progress, Cancel);
                if (ready) driver = physics.At(frame);
                PhysicsApplied = ready;
                if (physics.Warning != null && !Warnings.Contains(physics.Warning)) Warnings.Add(physics.Warning);
            }

            var morphs = Model.morphs;
            var offsets = Morphs(frame, overrides);
            var pose = MmdPose.Evaluate(Skeleton, Motion, frame, false, 3, offsets, driver);
            for (int i = 0; i < Skeleton.bones.Count && i < bones.Length; i++)
            {
                bones[i].localPosition = Convert(pose.position[i]);
                bones[i].localRotation = MmdRetarget.Convert(pose.rotation[i]);
            }

            for (int i = 0; i < morphs.Count; i++)
                if (shape[i] >= 0) renderer.SetBlendShapeWeight(shape[i], weight[i] * 100);
            DeformSoft();
            MoveUv();
            Shade(frame);

            var visible = true;
            if (Motion.properties.Count > 0) visible = Motion.properties[MmdCurve.Index(Motion.properties, frame, k => k.frame)].visible;
            renderer.enabled = visible;
        }

        /// <summary>SDEF(球面変形)とQDEF(デュアルクォータニオン)を、ボーンの姿勢から計算する。</summary>
        void DeformSoft()
        {
            if (soft.Length == 0) return;
            foreach (var i in soft) morphed[i] = restPositions[i];
            for (int m = 0; m < Model.morphs.Count; m++)
            {
                if (Model.morphs[m].type != MmdModel.MorphType.Vertex || weight[m] == 0) continue;
                foreach (var o in Model.morphs[m].vertices)
                    if (o.vertex >= 0 && o.vertex < morphed.Length && Model.vertices[o.vertex].deform >= 3)
                        morphed[o.vertex] += Convert(o.offset) * weight[m];
            }
            var count = Model.bones.Count;
            int Bone(int index) => index >= 0 && index < count ? index : 0;
            Vector3 Move(int b, Vector3 p) => bones[b].localPosition + bones[b].localRotation * (p - Convert(Model.bones[b].position));
            foreach (var i in soft)
            {
                var v = Model.vertices[i];
                var p = morphed[i];
                Quaternion turn;
                if (v.deform == 3 && count > 0)
                {
                    int a = Bone(v.bones[0]), b = Bone(v.bones[1]);
                    float w0 = Mathf.Clamp01(v.weights[0]), w1 = 1 - w0;
                    // 球面ブレンドスキニング(Kavan・Žára 2005): 回転は球面補間し、回転中心 C は線形に混ぜる。
                    // PMX の R0・R1 による中心の補正は使わない(MMD 本体とは曲げた部分が少し違う可能性がある)
                    var c = Convert(v.sdefC);
                    turn = Quaternion.Slerp(bones[a].localRotation, bones[b].localRotation, w1);
                    positions[i] = turn * (p - c) + Move(a, c) * w0 + Move(b, c) * w1;
                }
                else if (count > 0)
                {
                    Vector4 real = Vector4.zero, dual = Vector4.zero, first = Vector4.zero;
                    for (int k = 0; k < 4; k++)
                    {
                        var w = v.weights[k];
                        if (w <= 0) continue;
                        var b = Bone(v.bones[k]);
                        var q = bones[b].localRotation;
                        var t = Move(b, Vector3.zero);
                        var d = new Quaternion(t.x, t.y, t.z, 0) * q;
                        var rv = new Vector4(q.x, q.y, q.z, q.w);
                        if (first == Vector4.zero) first = rv;
                        else if (Vector4.Dot(first, rv) < 0) w = -w;
                        real += rv * w;
                        dual += new Vector4(d.x, d.y, d.z, d.w) * (0.5f * w);
                    }
                    var length = real.magnitude;
                    if (length < 1e-6f) { positions[i] = p; continue; }
                    real /= length; dual /= length;
                    turn = new Quaternion(real.x, real.y, real.z, real.w);
                    var moved = new Quaternion(dual.x, dual.y, dual.z, dual.w) * Quaternion.Inverse(turn);
                    positions[i] = turn * p + new Vector3(moved.x, moved.y, moved.z) * 2;
                }
                else continue;
                normals[i] = turn * restNormals[i];
            }
            mesh.vertices = positions;
            mesh.normals = normals;
        }

        void MoveUv()
        {
            var moved = false;
            for (int i = 0; i < Model.morphs.Count; i++)
                if (Model.morphs[i].type == MmdModel.MorphType.Uv && weight[i] != 0) moved = true;
            if (!moved && !uvMoved) return;
            Array.Copy(baseUv, uv, uv.Length);
            for (int i = 0; i < Model.morphs.Count; i++)
            {
                if (Model.morphs[i].type != MmdModel.MorphType.Uv || weight[i] == 0) continue;
                foreach (var o in Model.morphs[i].uvs)
                    if (o.vertex >= 0 && o.vertex < uv.Length) uv[o.vertex] += new Vector2(o.offset.x, -o.offset.y) * weight[i];
            }
            mesh.uv = uv;
            uvMoved = moved;
        }

        /// <summary>材質モーフとVMDの照明を、元の値から毎回計算し直す。</summary>
        void Shade(float frame)
        {
            var color = DefaultLight;
            var direction = DefaultLightDirection;
            var lights = LightMotion != null && LightMotion.lights.Count > 0 ? LightMotion.lights : Motion.lights;
            if (lights.Count > 0)
            {
                var at = MmdCurve.Index(lights, frame, k => k.frame);
                var a = lights[at];
                var b = lights[Math.Min(at + 1, lights.Count - 1)];
                var t = b.frame > a.frame ? Mathf.Clamp01((frame - a.frame) / (b.frame - a.frame)) : 0;
                color = Color.Lerp(a.color, b.color, t);
                direction = Vector3.Lerp(a.direction, b.direction, t);
                if (direction.sqrMagnitude < 1e-6f) direction = DefaultLightDirection;
            }
            var light = MmdRetarget.Convert(direction).normalized;

            var count = Model.materials.Count;
            var mul = new float[count][];
            var add = new float[count][];
            for (int i = 0; i < Model.morphs.Count; i++)
            {
                if (Model.morphs[i].type != MmdModel.MorphType.Material || weight[i] == 0) continue;
                var w = weight[i];
                foreach (var o in Model.morphs[i].materials)
                {
                    var values = Values(o);
                    for (int k = 0; k < count; k++)
                    {
                        if (o.material >= 0 && o.material != k) continue;
                        if (mul[k] == null) { mul[k] = Enumerable.Repeat(1f, values.Length).ToArray(); add[k] = new float[values.Length]; }
                        for (int c = 0; c < values.Length; c++)
                            if (o.add) add[k][c] += values[c] * w;
                            else mul[k][c] *= Mathf.LerpUnclamped(1, values[c], w);
                    }
                }
            }

            for (int k = 0; k < count; k++)
            {
                var source = Model.materials[k];
                float V(int c, float value) => mul[k] == null ? value : value * mul[k][c] + add[k][c];
                Vector4 Four(int at, Vector4 value) => new Vector4(V(at, value.x), V(at + 1, value.y), V(at + 2, value.z), V(at + 3, value.w));
                var m = materials[k];
                var diffuse = Four(0, source.diffuse);
                m.SetVector("_Diffuse", diffuse);
                m.SetVector("_Specular", new Vector4(V(4, source.specular.r), V(5, source.specular.g), V(6, source.specular.b), 0));
                m.SetFloat("_Power", V(7, source.specularPower));
                m.SetVector("_Ambient", new Vector4(V(8, source.ambient.r), V(9, source.ambient.g), V(10, source.ambient.b), 0));
                m.SetVector("_TexFactor", Factor(17));
                m.SetVector("_SphereFactor", Factor(21));
                m.SetVector("_ToonFactor", Factor(25));
                m.SetVector("_MmdLightColor", (Vector4)color);
                m.SetVector("_MmdLightDir", light);
                if (edges[k] != null)
                {
                    edges[k].SetVector("_Diffuse", diffuse);
                    edges[k].SetVector("_EdgeColor", Four(11, source.edgeColor));
                    edges[k].SetFloat("_EdgeSize", Mathf.Max(0, V(15, source.edgeSize)));
                }

                // テクスチャの係数は元の値が1
                Vector4 Factor(int at) => Four(at, Vector4.one);
            }
        }

        /// <summary>材質モーフの値を順に並べる。14番と16番は使わない。</summary>
        static float[] Values(MmdModel.MaterialOffset o) => new[]
        {
            o.diffuse.x, o.diffuse.y, o.diffuse.z, o.diffuse.w,
            o.specular.x, o.specular.y, o.specular.z, o.power,
            o.ambient.x, o.ambient.y, o.ambient.z,
            o.edgeColor.x, o.edgeColor.y, o.edgeColor.z, o.edgeColor.w, o.edgeSize, 0,
            o.texture.x, o.texture.y, o.texture.z, o.texture.w,
            o.sphere.x, o.sphere.y, o.sphere.z, o.sphere.w,
            o.toon.x, o.toon.y, o.toon.z, o.toon.w,
        };

        // ---- 描画 ----

        void Aim(float frame, float aspect)
        {
            var view = CameraMotion != null && CameraMotion.cameras.Count > 0
                ? MmdCamera.Evaluate(CameraMotion, new MmdCameraSettings { mode = MmdCameraMode.Original, scale = Scale }, frame / VmdMotion.Fps, Scale, aspect)
                : null;
            if (view is MmdCamera.View v)
            {
                camera.transform.SetPositionAndRotation(v.position, Quaternion.Euler(v.euler));
                camera.orthographic = v.orthographic;
                camera.fieldOfView = v.fov;
                camera.orthographicSize = v.orthoSize;
                var depth = Mathf.Max(100, v.position.magnitude + 200);
                camera.nearClipPlane = v.orthographic ? -depth : 0.01f;
                camera.farClipPlane = depth;
                return;
            }
            // 全身が入る位置。モデルは +Z を向いている
            camera.orthographic = false;
            camera.fieldOfView = 30;
            var half = Mathf.Max(0.1f, Mathf.Max(bounds.extents.y, bounds.extents.x / Mathf.Max(0.1f, aspect)));
            var distance = (half * 1.12f / Mathf.Tan(15 * Mathf.Deg2Rad) + bounds.extents.z) * Mathf.Clamp(Zoom, 0.05f, 20);
            var turn = Quaternion.Euler(Pitch, 180 + Yaw, 0);
            camera.transform.SetPositionAndRotation(bounds.center - turn * Vector3.forward * distance, turn);
            camera.nearClipPlane = Mathf.Max(0.01f, distance / 1000);
            camera.farClipPlane = distance * 4 + 100;
        }

        /// <summary>
        /// 直前の Pose を描く。返すテクスチャは呼び出し側で破棄する。画素の値は MMD と同じガンマ空間のバイト値で、
        /// そのままPNGにできる(linear として作ってある)。
        /// </summary>
        public Texture2D Render(float frame, int width, int height)
        {
            width = Mathf.Clamp(width, 16, MaxImageSize);
            height = Mathf.Clamp(height, 16, MaxImageSize);
            Aim(frame, width / (float)height);
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear, 4);
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                GL.Clear(true, true, Background);
                camera.targetTexture = target;
                camera.aspect = width / (float)height;
                camera.Render();
                RenderTexture.active = target;
                var image = new Texture2D(width, height, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave };
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply(false);
                return image;
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}

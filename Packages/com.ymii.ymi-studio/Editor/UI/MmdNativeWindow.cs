using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Ymi.PhotoStudio.Mmd;

namespace Ymi.PhotoStudio
{
    /// <summary>PMX/PMDを直接表示して再生する窓。覚えるのはパスと時刻だけで、表示用の物は開き直す。</summary>
    public sealed class MmdNativeWindow : EditorWindow
    {
        [SerializeField] string modelPath = "", motionPath = "", facePath = "", cameraPath = "";
        [SerializeField] float frame, yaw, pitch, zoom = 1;
        [SerializeField] bool physics = true;
        [SerializeField] int physicsMode;
        [SerializeField] MmdSimSettings custom = MmdSimSettings.Preset(0);

        MmdViewer viewer;
        Texture2D shown;
        string error = "", loaded = "";
        bool playing, dirty = true;
        double startedAt;
        float startFrame;
        Vector2 scroll;

        [MenuItem("Tools/Ymi Studio/MMD Native (PMX表示)")]
        static void Open() => GetWindow<MmdNativeWindow>("MMD Native").minSize = new Vector2(360, 480);

        void OnEnable()
        {
            loaded = "";
            dirty = true;
            EditorApplication.update += Tick;
        }

        void OnDisable()
        {
            EditorApplication.update -= Tick;
            playing = false;
            Close3D();
        }

        void Close3D()
        {
            viewer?.Dispose();
            viewer = null;
            if (shown != null) DestroyImmediate(shown);
            shown = null;
        }

        void Tick()
        {
            if (!playing || viewer == null) return;
            var next = startFrame + (float)(EditorApplication.timeSinceStartup - startedAt) * VmdMotion.Fps;
            if (next >= viewer.LastFrame) { next = viewer.LastFrame; playing = false; }
            frame = next;
            dirty = true;
            Repaint();
        }

        /// <summary>モデルは一度だけ読み、モーションの指定が変わったら読み直す。</summary>
        void Ensure()
        {
            var key = string.Join("|", modelPath, motionPath, facePath, cameraPath);
            if (key == loaded && (viewer == null || viewer.Alive)) return;
            loaded = key;
            error = "";
            Close3D();
            if (string.IsNullOrEmpty(modelPath)) return;
            try
            {
                viewer = MmdViewer.Open(modelPath);
                if (motionPath != "") viewer.Motion = Path.GetExtension(motionPath).ToLowerInvariant() == ".vpd" ? VpdReader.Read(motionPath) : VmdReader.Read(motionPath);
                if (facePath != "") viewer.Face = VmdReader.Read(facePath);
                if (cameraPath != "") viewer.CameraMotion = VmdReader.Read(cameraPath);
                dirty = true;
            }
            catch (Exception e)
            {
                error = e.Message;
                Close3D();
            }
        }

        void PathRow(string label, ref string path, string extensions)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(label, GUILayout.Width(80));
                EditorGUILayout.LabelField(path == "" ? "(なし)" : Path.GetFileName(path));
                if (GUILayout.Button("選ぶ", GUILayout.Width(48)))
                {
                    var picked = EditorUtility.OpenFilePanel(label, "", extensions);
                    if (!string.IsNullOrEmpty(picked)) { path = picked; playing = false; }
                }
                using (new EditorGUI.DisabledScope(path == ""))
                    if (GUILayout.Button("外す", GUILayout.Width(48))) { path = ""; playing = false; }
            }
        }

        void OnGUI()
        {
            PathRow("モデル", ref modelPath, "pmx,pmd");
            PathRow("モーション", ref motionPath, "vmd,vpd");
            PathRow("表情", ref facePath, "vmd");
            PathRow("カメラ", ref cameraPath, "vmd");
            Ensure();
            if (error != "") EditorGUILayout.HelpBox(error, MessageType.Error);
            if (viewer == null)
            {
                EditorGUILayout.HelpBox("PMX/PMDを選ぶと表示します。利用条件を確認したモデルを使ってください。物理演算は独自実装で、MMD本体と同じ見た目にはなりません。", MessageType.Info);
                return;
            }

            var toEnd = false;
            EditorGUI.BeginChangeCheck();
            var last = Mathf.Max(1, viewer.LastFrame);
            var seek = EditorGUILayout.Slider("フレーム", frame, 0, last);
            if (cameraPath == "")
            {
                yaw = EditorGUILayout.Slider("向き", yaw, -180, 180);
                pitch = EditorGUILayout.Slider("上下", pitch, -89, 89);
                zoom = EditorGUILayout.Slider("距離", zoom, 0.1f, 3);
            }
            using (new EditorGUI.DisabledScope(viewer.Model.rigidBodies.Count == 0))
            {
                physics = EditorGUILayout.Toggle("物理演算", physics);
                physicsMode = EditorGUILayout.Popup("物理モード", physicsMode, MmdSimSettings.Names);
                if (physicsMode == MmdSimSettings.Names.Length - 1)
                {
                    custom.gravity = EditorGUILayout.Slider("重力", custom.gravity, 0, 300);
                    custom.dampingScale = EditorGUILayout.Slider("減衰の倍率", custom.dampingScale, 0, 2);
                    custom.substeps = EditorGUILayout.IntSlider("サブステップ", custom.substeps, 1, 32);
                    custom.iterations = EditorGUILayout.IntSlider("反復", custom.iterations, 1, 10);
                    custom.wind = EditorGUILayout.Vector3Field("風", custom.wind);
                    custom.ground = EditorGUILayout.Toggle("床に当てる", custom.ground);
                }
                if (physicsMode == 0) EditorGUILayout.LabelField("「MMD互換重視」は目標の名前です。MMD本体との比較はしていません。", EditorStyles.wordWrappedMiniLabel);
                // 全体を先に計算しておくと、どこへ移動してもすぐ表示できる
                if (GUILayout.Button("物理を最後まで計算")) toEnd = true;
            }
            if (EditorGUI.EndChangeCheck())
            {
                if (toEnd) seek = viewer.LastFrame;
                if (seek != frame) { frame = seek; playing = false; }
                dirty = true;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(playing ? "停止" : "再生"))
                {
                    playing = !playing;
                    if (playing)
                    {
                        if (frame >= viewer.LastFrame) frame = 0;
                        startFrame = frame;
                        startedAt = EditorApplication.timeSinceStartup;
                    }
                }
                if (GUILayout.Button("PNG保存")) Save();
            }
            if (viewer.Warnings.Count > 0)
            {
                scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.MaxHeight(54));
                foreach (var warning in viewer.Warnings.Distinct().Take(30)) EditorGUILayout.LabelField(warning, EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.EndScrollView();
            }

            var area = GUILayoutUtility.GetRect(10, 10, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (Event.current.type != EventType.Repaint || area.width < 16 || area.height < 16) return;
            var scale = EditorGUIUtility.pixelsPerPoint;
            int width = Mathf.Min(2048, Mathf.RoundToInt(area.width * scale)), height = Mathf.Min(2048, Mathf.RoundToInt(area.height * scale));
            if (dirty || shown == null || shown.width != width || shown.height != height)
            {
                var image = Capture(width, height);
                // 画面表示は sRGB のテクスチャへバイト値のまま移す
                if (shown != null) DestroyImmediate(shown);
                shown = new Texture2D(image.width, image.height, TextureFormat.RGBA32, false, false) { hideFlags = HideFlags.HideAndDontSave };
                shown.SetPixels32(image.GetPixels32());
                shown.Apply(false);
                DestroyImmediate(image);
                dirty = false;
            }
            GUI.DrawTexture(area, shown, ScaleMode.ScaleToFit, false);
        }

        /// <summary>画面表示とPNG保存で同じ向き・距離を使う。</summary>
        Texture2D Capture(int width, int height)
        {
            viewer.Yaw = yaw;
            viewer.Pitch = pitch;
            viewer.Zoom = zoom;
            viewer.Physics = physics;
            viewer.SimSettings = physicsMode == MmdSimSettings.Names.Length - 1 ? custom : MmdSimSettings.Preset(physicsMode);
            var shownProgress = false;
            viewer.Progress = done => { shownProgress = true; return !EditorUtility.DisplayCancelableProgressBar("MMD", "物理演算を先頭から計算しています", done); };
            try { viewer.Pose(frame); }
            finally { if (shownProgress) EditorUtility.ClearProgressBar(); }
            return viewer.Render(frame, width, height);
        }

        void Save()
        {
            var path = EditorUtility.SaveFilePanel("PNGを保存", "", "mmd_" + Mathf.RoundToInt(frame), "png");
            if (string.IsNullOrEmpty(path)) return;
            var image = Capture(1920, 1080);
            try { File.WriteAllBytes(path, image.EncodeToPNG()); }
            finally { DestroyImmediate(image); }
        }
    }
}

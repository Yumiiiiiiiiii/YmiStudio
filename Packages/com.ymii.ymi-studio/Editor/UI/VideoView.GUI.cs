using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public sealed partial class VideoView
    {
        static readonly string[] Libraries = { "モーション", "2人の動き", "カメラ", "テンプレート", "演出", "アバター", "音声", "出力", "キュー" };
        static readonly string[] AutoLabels = { "まばたき", "呼吸", "頭の微動", "視線の微動", "重心の揺れ", "肩の上下", "指の微動", "表情の変化" };
        int library;
        Vector2 libraryScroll, inspectorScroll;
        float timelineHeight = 280;

        public void OnGUI(Rect area)
        {
            if (area.width < 100 || float.IsNaN(area.width)) return;
            if (Event.current.type == EventType.Layout) PruneSelection();
            HandleKeys();
            var top = new Rect(area.x, area.y, area.width, 24);
            // 低いウィンドウではタイムライン、狭いウィンドウでは左右のパネルを縮めてプレビューを残す
            var timeline = Mathf.Clamp(area.height * 0.36f, 110, timelineHeight);
            narrow = area.width < 760;
            var leftWidth = narrow ? 0 : area.width < 1100 ? 192 : 230;
            var rightWidth = narrow ? 0 : area.width < 1100 ? 220 : 290;
            var timelineRect = new Rect(area.x, area.yMax - timeline, area.width, timeline);
            var middle = new Rect(area.x, top.yMax, area.width, Mathf.Max(100, timelineRect.y - top.yMax));
            var left = new Rect(middle.x, middle.y, leftWidth, middle.height);
            var right = new Rect(middle.xMax - rightWidth, middle.y, rightWidth, middle.height);
            var center = new Rect(left.xMax, middle.y, Mathf.Max(100, right.x - left.xMax), middle.height);
            // 狭いときは片方ずつプレビューの上に重ねる
            if (narrow && drawer == 1) left = new Rect(middle.x, middle.y, Mathf.Min(230, middle.width), middle.height);
            if (narrow && drawer == 2) right = new Rect(middle.xMax - Mathf.Min(290, middle.width), middle.y, Mathf.Min(290, middle.width), middle.height);

            TopBar(top);
            var covered = narrow && drawer != 0;
            if (!covered) Preview(center);
            if (left.width > 0) Panel(left, LibraryPanel, ref libraryScroll);
            if (right.width > 0) Panel(right, Inspector, ref inspectorScroll);
            if (covered) Preview(drawer == 1 ? new Rect(left.xMax, middle.y, Mathf.Max(0, middle.xMax - left.xMax), middle.height)
                                             : new Rect(middle.x, middle.y, Mathf.Max(0, right.x - middle.x), middle.height));
            Timeline(timelineRect);
        }

        bool narrow;
        int drawer;     // 狭い画面で開いているパネル(1 = ライブラリ, 2 = 設定)

        static void Panel(Rect r, Action draw, ref Vector2 scroll)
        {
            GUI.Box(r, GUIContent.none, EditorStyles.helpBox);
            GUILayout.BeginArea(new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 8));
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUIUtility.labelWidth = 96;
            draw();
            EditorGUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        static bool Button(string text, params GUILayoutOption[] options) => GUILayout.Button(text, options);

        void TopBar(Rect r)
        {
            GUILayout.BeginArea(r, EditorStyles.toolbar);
            GUILayout.BeginHorizontal();
            var w = GUILayout.ExpandWidth(false);
            if (GUILayout.Button("← 写真", EditorStyles.toolbarButton, w)) EditorApplication.delayCall += () => Window.SetVideoMode(false);
            if (narrow)
            {
                if (GUILayout.Toggle(drawer == 1, "ライブラリ", EditorStyles.toolbarButton, w) != (drawer == 1)) drawer = drawer == 1 ? 0 : 1;
                if (GUILayout.Toggle(drawer == 2, "設定", EditorStyles.toolbarButton, w) != (drawer == 2)) drawer = drawer == 2 ? 0 : 2;
            }
            if (GUILayout.Button("写真の状態から新規", EditorStyles.toolbarButton, w)) NewFromPhoto();
            if (GUILayout.Button("保存", EditorStyles.toolbarButton, w)) EditorApplication.delayCall += () => Save();
            if (GUILayout.Button("読込", EditorStyles.toolbarButton, w)) EditorApplication.delayCall += () => Load();
            if (GUILayout.Button("↶", EditorStyles.toolbarButton, w)) Undo();
            if (GUILayout.Button("↷", EditorStyles.toolbarButton, w)) Redo();
            AutoKey = GUILayout.Toggle(AutoKey, "Auto Key", EditorStyles.toolbarButton, w);
            var record = GUILayout.Toggle(Recording, "● 収録", EditorStyles.toolbarButton, w);
            if (record != Recording) { Recording = record; if (record) Play(true); else { Recording = true; Play(false); } }
            if (GUILayout.Button("出力をキューに追加", EditorStyles.toolbarButton, w)) { Enqueue(); library = Libraries.Length - 1; }
            GUILayout.Label(status, EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            var title = EditorGUILayout.DelayedTextField(Project.title, GUILayout.Width(160));
            if (title != Project.title) Edit("title", () => Project.title = title);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        // ---------------- 素材 ----------------

        void ActorPicker()
        {
            var names = Window.VideoSources.Select((s, i) => (char)('A' + i) + ": " + s.name).ToArray();
            if (names.Length > 0) targetActor = EditorGUILayout.Popup("対象", Mathf.Clamp(targetActor, 0, names.Length - 1), names);
        }

        void LibraryPanel()
        {
            library = EditorGUILayout.Popup(library, Libraries);
            if (Window.VideoSources.Count == 0) { EditorGUILayout.HelpBox("写真モードでアバターを選んでください。", MessageType.Info); return; }
            switch (library)
            {
                case 0:
                    ActorPicker();
                    EditorGUILayout.HelpBox("現在のフレームに追加します。", MessageType.None);
                    foreach (var category in MotionLibrary.Categories)
                    {
                        GUILayout.Label(category, EditorStyles.boldLabel);
                        foreach (var m in MotionLibrary.All.Where(m => m.category == category))
                            if (Button($"{m.name}  {m.length:0.#}秒")) AddMotion(targetActor, m.id);
                    }
                    break;
                case 1:
                    foreach (var d in DuoMotions.All) if (Button($"{d.name}  {d.length:0.#}秒")) AddDuo(d.id);
                    break;
                case 2:
                    camera = Mathf.Clamp(EditorGUILayout.IntPopup("カメラ", camera, new[] { "Camera A", "Camera B", "Camera C", "Camera D" }, new[] { 0, 1, 2, 3 }), 0, 3);
                    if (Button("このフレームからこのカメラに切り替え")) AddCut(camera);
                    if (Button("今のプレビューの位置をキーにする")) KeyCamera();
                    GUILayout.Label("カメラワーク", EditorStyles.boldLabel);
                    foreach (var m in Content.Moves) if (Button($"{m.name}  {m.length:0}秒")) AddCameraMove(m.id);
                    break;
                case 3:
                    EditorGUILayout.HelpBox("今のタイムラインを置き換えます(元に戻せます)。", MessageType.None);
                    foreach (var t in Content.Templates)
                    {
                        if (Button($"{t.name}  {t.seconds:0}秒" + (t.pair ? " (2人)" : "") + (t.vertical ? " 縦" : ""))) ApplyTemplate(t.id);
                        GUILayout.Label(t.description, EditorStyles.wordWrappedMiniLabel);
                    }
                    break;
                case 4:
                    EditorGUILayout.HelpBox("値を変えると今のフレームにキーが打たれます。", MessageType.None);
                    foreach (var group in new[] { "fx", "post", "light", "env" })
                    {
                        GUILayout.Label(group == "fx" ? "演出" : group == "post" ? "画作り" : group == "light" ? "ライトと影" : "背景と風", EditorStyles.boldLabel);
                        foreach (var c in Channels.All.Where(c => c.group == group)) ChannelField("scene", c);
                    }
                    break;
                case 5: AvatarPanel(); break;
                case 6: AudioPanel(); break;
                case 7: OutputPanel(); break;
                case 8: QueuePanel(); break;
            }
        }

        public void AddCut(int cameraIndex) => Edit("cut", () =>
        {
            Project.cuts.RemoveAll(c => c.frame == Frame);
            Project.cuts.Add(new Cut { frame = Frame, camera = cameraIndex, transition = Transition.Cut, duration = Project.Frame(0.5) });
        });

        /// <summary>いま表示しているカメラの位置・向き・焦点距離をまとめてキーにする。</summary>
        public void KeyCamera()
        {
            var target = "camera" + camera;
            foreach (var name in new[] { "position", "pitch", "yaw", "roll", "focal" }) AddKey(target, name);
        }

        void ChannelField(string target, Channel c)
        {
            GUILayout.BeginHorizontal();
            var keyed = Project.Find(target, c.name)?.keys.Any(k => k.frame == Frame) ?? false;
            if (GUILayout.Button(keyed ? "◆" : "◇", EditorStyles.miniButton, GUILayout.Width(22))) AddKey(target, c.name);
            if (c.text)
            {
                var text = CurrentText(target, c);
                var next = EditorGUILayout.DelayedTextField(c.label, text);
                if (next != text) SetValue(target, c.name, null, next);
            }
            else
            {
                var v = Current(target, c);
                EditorGUI.BeginChangeCheck();
                if (v.Length == 3 && c.name.StartsWith("color"))
                {
                    var color = EditorGUILayout.ColorField(c.label, new Color(v[0], v[1], v[2]));
                    v = new[] { color.r, color.g, color.b };
                }
                else if (v.Length == 3 && c.name.EndsWith(".color"))
                {
                    var color = EditorGUILayout.ColorField(c.label, new Color(v[0], v[1], v[2]));
                    v = new[] { color.r, color.g, color.b };
                }
                else if (v.Length == 3)
                {
                    var vector = EditorGUILayout.Vector3Field(c.label, new Vector3(v[0], v[1], v[2]));
                    v = new[] { vector.x, vector.y, vector.z };
                }
                else if (c.discrete && c.max <= 1) v = new[] { EditorGUILayout.Toggle(c.label, v[0] > 0.5f) ? 1f : 0f };
                else if (c.min > float.MinValue && c.max < float.MaxValue) v = new[] { EditorGUILayout.Slider(c.label, v[0], c.min, c.max) };
                else v = new[] { EditorGUILayout.FloatField(c.label, v[0]) };
                if (EditorGUI.EndChangeCheck()) SetValue(target, c.name, v);
            }
            GUILayout.EndHorizontal();
        }

        void AvatarPanel()
        {
            ActorPicker();
            var target = "actor" + targetActor;
            GUILayout.Label("配置・顔・視線・揺れ物", EditorStyles.boldLabel);
            foreach (var c in Channels.All.Where(c => c.group == "actor" && !c.text)) ChannelField(target, c);
            if (targetActor < Project.baseState.actors.Count)
            {
                var sim = Project.baseState.actors[targetActor].physics.enabled;
                var on = EditorGUILayout.Toggle("揺れ物を動かす", sim);
                if (on != sim) Edit("physics", () => Project.baseState.actors[targetActor].physics.enabled = on);
            }
            GUILayout.Label("表情", EditorStyles.boldLabel);
            var state = Project.baseState.actors;
            if (targetActor >= state.Count) return;
            var expressions = ExpressionLibrary.All;
            var current = CurrentText(target, Channels.Get(target, "expression"));
            var index = Mathf.Max(0, expressions.FindIndex(e => e.id == current));
            var next = EditorGUILayout.Popup("表情", index, expressions.Select(e => e.name).ToArray());
            if (next != index) SetValue(target, "expression", null, expressions[next].id);
            var gaze = CurrentText(target, Channels.Get(target, "gaze"));
            var gazes = new[] { "Camera", "Partner", "Pose", "Point" };
            var g = Mathf.Max(0, Array.IndexOf(gazes, gaze));
            var picked = EditorGUILayout.Popup("視線", g, new[] { "カメラ", "相手", "ポーズのまま", "指定点" });
            if (picked != g) SetValue(target, "gaze", null, gazes[picked]);

            GUILayout.Label("自動の動き(同じ設定なら毎回同じ)", EditorStyles.boldLabel);
            var auto = Project.Auto(targetActor);
            EditorGUI.BeginChangeCheck();
            var flags = new[] { auto.blink, auto.breath, auto.head, auto.eyes, auto.sway, auto.shoulders, auto.fingers, auto.face };
            for (int i = 0; i < flags.Length; i++) flags[i] = EditorGUILayout.Toggle(AutoLabels[i], flags[i]);
            var strength = EditorGUILayout.Slider("強さ", auto.strength, 0, 2);
            var speed = EditorGUILayout.Slider("速さ", auto.speed, 0.2f, 3);
            var frequency = EditorGUILayout.Slider("まばたき頻度", auto.frequency, 0.2f, 3);
            var random = EditorGUILayout.Slider("ランダム性", auto.randomness, 0, 1);
            var seed = EditorGUILayout.IntField("シード値", auto.seed);
            if (EditorGUI.EndChangeCheck())
                Edit("auto", () =>
                {
                    auto = Project.Auto(targetActor);
                    auto.blink = flags[0]; auto.breath = flags[1]; auto.head = flags[2]; auto.eyes = flags[3];
                    auto.sway = flags[4]; auto.shoulders = flags[5]; auto.fingers = flags[6]; auto.face = flags[7];
                    auto.strength = strength; auto.speed = speed; auto.frequency = frequency; auto.randomness = random; auto.seed = seed;
                });

            GUILayout.Label("衣装・小物の表示(Edit Modeでも使えます)", EditorStyles.boldLabel);
            Sync();
            if (targetActor < Engine.Session.Rigs.Count)
                foreach (var r in Engine.Session.Rigs[targetActor].Renderers.Where(r => r != null).Take(60))
                    ChannelField(target, Channels.Get(target, "show:" + r.name));
            EditorGUILayout.HelpBox("EXメニューの値は、Play Modeで接続して「● 収録」か Auto Key を ON にして操作すると記録されます。", MessageType.None);
            if (Button("体の動きを AnimationClip に書き出す")) EditorApplication.delayCall += ExportClip;
        }

        void AudioPanel()
        {
            if (!FFmpeg.Available) EditorGUILayout.HelpBox("音声の読み込みには FFmpeg が必要です。", MessageType.Warning);
            if (Button("音声ファイルを追加(WAV / MP3 / OGG など)"))
                EditorApplication.delayCall += () =>
                {
                    var path = EditorUtility.OpenFilePanel("音声", "", "wav,mp3,ogg,flac,m4a,aac");
                    if (!string.IsNullOrEmpty(path)) AddAudio(path);
                };
            foreach (var a in Project.audio.ToList())
            {
                GUILayout.BeginVertical(EditorStyles.helpBox);
                GUILayout.Label(Path.GetFileName(a.path), EditorStyles.miniBoldLabel);
                EditorGUI.BeginChangeCheck();
                var start = EditorGUILayout.FloatField("開始(秒)", a.start);
                var trim = EditorGUILayout.FloatField("頭を切る(秒)", a.trim);
                var length = EditorGUILayout.FloatField("長さ(0=全部)", a.length);
                var volume = EditorGUILayout.Slider("音量", a.volume, 0, 2);
                var fadeIn = EditorGUILayout.FloatField("フェードイン", a.fadeIn);
                var fadeOut = EditorGUILayout.FloatField("フェードアウト", a.fadeOut);
                var mute = EditorGUILayout.Toggle("ミュート", a.mute);
                var loop = EditorGUILayout.Toggle("ループ", a.loop);
                var lip = EditorGUILayout.IntPopup("口パク", a.lipActor, new[] { "なし", "A", "B" }, new[] { -1, 0, 1 });
                var lipStrength = EditorGUILayout.Slider("口の開き", a.lipStrength, 0, 1.5f);
                if (EditorGUI.EndChangeCheck())
                    Edit("audio" + a.path, () =>
                    {
                        a.start = Mathf.Max(0, start); a.trim = Mathf.Max(0, trim); a.length = Mathf.Max(0, length); a.volume = volume;
                        a.fadeIn = Mathf.Max(0, fadeIn); a.fadeOut = Mathf.Max(0, fadeOut); a.mute = mute; a.loop = loop; a.lipActor = lip; a.lipStrength = lipStrength;
                    });
                if (Button("削除")) Edit("audio-remove", () => Project.audio.Remove(a));
                GUILayout.EndVertical();
            }
        }

        public void AddAudio(string path) => Edit("audio-add", () => Project.audio.Add(new AudioItem { path = path, start = (float)Project.Time(Frame) }));

        static readonly (string name, int w, int h)[] Sizes =
        {
            ("1280×720", 1280, 720), ("1920×1080", 1920, 1080), ("2560×1440", 2560, 1440), ("3840×2160", 3840, 2160), ("7680×4320", 7680, 4320),
            ("1080×1920 縦", 1080, 1920), ("2160×3840 縦", 2160, 3840), ("1080×1080", 1080, 1080), ("カスタム", 0, 0),
        };
        static readonly (string name, int num, int den)[] Rates =
        {
            ("23.976", 24000, 1001), ("24", 24, 1), ("25", 25, 1), ("29.97", 30000, 1001), ("30", 30, 1),
            ("50", 50, 1), ("59.94", 60000, 1001), ("60", 60, 1), ("120", 120, 1),
        };

        void OutputPanel()
        {
            var o = Project.output;
            EditorGUI.BeginChangeCheck();
            var copy = JsonUtility.FromJson<OutputSettings>(JsonUtility.ToJson(o));
            var size = Array.FindIndex(Sizes, s => s.w == copy.width && s.h == copy.height);
            if (size < 0) size = Sizes.Length - 1;
            var picked = EditorGUILayout.Popup("解像度", size, Sizes.Select(s => s.name).ToArray());
            if (picked != size && Sizes[picked].w > 0) { copy.width = Sizes[picked].w; copy.height = Sizes[picked].h; }
            copy.width = EditorGUILayout.DelayedIntField("幅", copy.width);
            copy.height = EditorGUILayout.DelayedIntField("高さ", copy.height);
            var rate = Array.FindIndex(Rates, r => r.num == copy.fpsNum && r.den == copy.fpsDen);
            var newRate = EditorGUILayout.Popup("fps", rate, Rates.Select(r => r.name).ToArray());
            if (newRate != rate && newRate >= 0) { copy.fpsNum = Rates[newRate].num; copy.fpsDen = Rates[newRate].den; }
            copy.fpsNum = EditorGUILayout.DelayedIntField("fps 分子", copy.fpsNum);
            copy.fpsDen = EditorGUILayout.DelayedIntField("fps 分母", copy.fpsDen);

            string Choice(string label, string value, string[] options)
            {
                var i = Mathf.Max(0, Array.IndexOf(options, value));
                return options[EditorGUILayout.Popup(label, i, options)];
            }
            copy.format = Choice("形式", copy.format, new[] { "mp4", "mov", "webm", "gif", "png", "pngalpha" });
            if (!FFmpeg.IsSequence(copy) && copy.format != "gif")
            {
                var codecs = copy.format == "webm" ? new[] { "vp9", "av1" } : copy.format == "mov" ? new[] { "h264", "hevc", "prores" } : new[] { "h264", "hevc", "av1" };
                copy.codec = Choice("コーデック", copy.codec, codecs);
                // このPCで実際に使えるものだけを選べるようにする
                var encoders = new[] { "cpu", "nvenc", "qsv", "amf", "alpha" }.Where(e =>
                {
                    if (e == "alpha") return (copy.format == "mov" && copy.codec == "prores") || (copy.format == "webm" && copy.codec == "vp9");
                    if (copy.codec == "vp9" || copy.codec == "prores") return e == "cpu";
                    return FFmpeg.Works(FFmpeg.Encoder(new OutputSettings { codec = copy.codec, encoder = e }));
                }).ToArray();
                if (encoders.Length > 0) copy.encoder = Choice("エンコード", copy.encoder, encoders);
                copy.quality = EditorGUILayout.IntSlider("品質(CRF/CQ)", copy.quality, 0, 51);
                copy.bitrate = EditorGUILayout.DelayedIntField("Mbps(0=品質指定)", copy.bitrate);
                copy.tenBit = EditorGUILayout.Toggle("10bit", copy.tenBit);
                copy.gop = EditorGUILayout.DelayedIntField("GOP", copy.gop);
            }
            copy.supersample = EditorGUILayout.Toggle("スーパーサンプリング", copy.supersample);
            copy.motionBlur = EditorGUILayout.IntSlider("モーションブラー", copy.motionBlur, 1, 8);
            copy.start = EditorGUILayout.DelayedIntField("開始フレーム", copy.start);
            copy.end = EditorGUILayout.DelayedIntField("終了(0=最後)", copy.end);
            copy.name = EditorGUILayout.DelayedTextField("ファイル名", copy.name);
            copy.folder = EditorGUILayout.DelayedTextField("保存先", copy.folder);
            if (EditorGUI.EndChangeCheck()) Edit("output", () => Project.output = copy);
            if (Button("保存先を選ぶ"))
                EditorApplication.delayCall += () =>
                {
                    var f = EditorUtility.OpenFolderPanel("保存先", Project.output.folder, "");
                    if (!string.IsNullOrEmpty(f)) Edit("folder", () => Project.output.folder = f);
                };
            var error = FFmpeg.Validate(o);
            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
            GUILayout.Label("FFmpeg: " + (FFmpeg.Exe ?? "見つかりません"), EditorStyles.wordWrappedMiniLabel);
            var path = EditorGUILayout.DelayedTextField("ffmpeg の指定", FFmpeg.CustomPath);
            if (path != FFmpeg.CustomPath) FFmpeg.CustomPath = path;
            if (Button("この設定でキューに追加")) { Enqueue(); library = Libraries.Length - 1; }
        }

        void QueuePanel()
        {
            if (RenderQueue.Jobs.Count == 0) GUILayout.Label("キューは空です。");
            foreach (var job in RenderQueue.Jobs.ToList())
            {
                GUILayout.BeginVertical(EditorStyles.helpBox);
                GUILayout.Label(Path.GetFileName(job.output), EditorStyles.boldLabel);
                var progress = job.Total > 0 ? job.Frame / (float)job.Total : 0;
                EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(), progress, $"{job.State} {job.Frame}/{job.Total}");
                GUILayout.Label($"{job.FramesPerSecond:0.0} fps  残り {(job.Remaining >= 0 && job.State == JobState.Running ? job.Remaining.ToString("0") + "秒" : "-")}\n" +
                    $"メモリ最大 {job.PeakMemory >> 20}MB  描画メモリ最大 {job.PeakGraphics >> 20}MB  空き {(RenderJob.FreeSpace(job.output) is var free && free < long.MaxValue ? (free >> 30) + "GB" : "不明")}", EditorStyles.wordWrappedMiniLabel);
                GUILayout.BeginHorizontal();
                if (job.State == JobState.Running && Button("一時停止")) job.Pause();
                if (job.State == JobState.Paused && Button("再開")) job.Resume();
                if ((job.State == JobState.Running || job.State == JobState.Paused || job.State == JobState.Waiting) && Button("取消")) job.Cancel();
                if ((job.State == JobState.Failed || job.State == JobState.Cancelled) && Button("再試行")) job.Retry();
                if (Button("▲", GUILayout.Width(24))) RenderQueue.Move(job, -1);
                if (Button("▼", GUILayout.Width(24))) RenderQueue.Move(job, 1);
                if (Button("開く")) EditorUtility.RevealInFinder(job.output);
                if (job.State != JobState.Running && Button("×", GUILayout.Width(24))) { job.Dispose(); RenderQueue.Jobs.Remove(job); }
                GUILayout.EndHorizontal();
                foreach (var line in job.Log.Skip(Math.Max(0, job.Log.Count - 4))) GUILayout.Label(line, EditorStyles.wordWrappedMiniLabel);
                GUILayout.EndVertical();
            }
            if (RenderQueue.Busy) Window.Repaint();
        }

        // ---------------- プレビューと再生 ----------------

        void Preview(Rect r)
        {
            if (r.width < 60) return;
            var twoRows = r.width < 620;    // 狭いときは長さと速度を2段目へ
            var bar = new Rect(r.x, r.yMax - (twoRows ? 46 : 24), r.width, twoRows ? 46 : 24);
            var view = new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - (twoRows ? 54 : 32));
            EditorGUI.DrawRect(view, new Color(0.1f, 0.1f, 0.11f));
            if (preview != null)
            {
                var aspect = preview.width / (float)preview.height;
                var w = Mathf.Min(view.width, view.height * aspect);
                var image = new Rect(view.center.x - w / 2, view.center.y - w / aspect / 2, w, w / aspect);
                if (Event.current.type == EventType.Repaint) GUI.DrawTexture(image, preview, ScaleMode.ScaleToFit, false);
            }
            CameraMouse(view);

            GUILayout.BeginArea(bar);
            GUILayout.BeginHorizontal();
            if (Button("|◀", GUILayout.Width(30))) Seek(Range.start);
            if (Button("◀", GUILayout.Width(30))) Seek(Frame - 1);
            if (Button(Playing ? "一時停止" : "再生", GUILayout.Width(70))) Play(!Playing);
            if (Button("■", GUILayout.Width(30))) { Play(false); Seek(Range.start); }
            if (Button("▶", GUILayout.Width(30))) Seek(Frame + 1);
            if (Button("▶|", GUILayout.Width(30))) Seek(Range.end - 1);
            var seconds = Project.Time(Frame);
            var fps = Math.Max(1, (int)Math.Round(Project.Fps));
            GUILayout.Label($"{(int)seconds / 60:00}:{(int)seconds % 60:00}:{Frame % fps:00}", EditorStyles.boldLabel, GUILayout.Width(70));
            var frame = EditorGUILayout.DelayedIntField(Frame, GUILayout.Width(48));
            if (frame != Frame) Seek(frame);
            GUILayout.Label("/" + Project.frames, GUILayout.Width(56));
            if (twoRows) { GUILayout.FlexibleSpace(); GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
            var total = EditorGUILayout.DelayedFloatField((float)Project.Duration, GUILayout.Width(40));
            if (!Mathf.Approximately(total, (float)Project.Duration) && total > 0) Edit("duration", () => Project.frames = Mathf.Max(1, Project.Frame(total)));
            GUILayout.Label("秒", GUILayout.Width(16));
            var rate = EditorGUILayout.FloatField(PlaybackRate, GUILayout.Width(32));
            PlaybackRate = Mathf.Clamp(rate, 0.1f, 4);
            GUILayout.Label("倍", GUILayout.Width(16));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        Vector2 drag;
        int dragCount;

        void CameraMouse(Rect view)
        {
            var e = Event.current;
            var id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.MouseDown && view.Contains(e.mousePosition)) { GUIUtility.hotControl = id; GUIUtility.keyboardControl = 0; dragCount++; e.Use(); return; }
            if (GUIUtility.hotControl == id && e.type == EventType.MouseUp) { GUIUtility.hotControl = 0; e.Use(); return; }
            var wheel = e.type == EventType.ScrollWheel && view.Contains(e.mousePosition);
            if (!wheel && !(GUIUtility.hotControl == id && e.type == EventType.MouseDrag)) return;
            var target = "camera" + camera;
            var info = Evaluator.Evaluate(Project, Frame);
            if (info.camera != camera) { camera = info.camera; target = "camera" + camera; }
            var c = info.state.camera;
            var rotation = Quaternion.Euler(c.euler);
            Sync();
            var head = Engine.Session.CameraTarget;
            var distance = Mathf.Max(0.2f, Vector3.Distance(c.position, head));
            var position = c.position;
            var euler = c.euler;
            if (wheel) position += rotation * Vector3.forward * (-e.delta.y * distance * 0.04f);
            else if (e.button == 0)
            {
                var pitch = Mathf.Clamp(Mathf.DeltaAngle(0, euler.x) + e.delta.y * 0.3f, -85, 85);
                var next = Quaternion.Euler(pitch, euler.y + e.delta.x * 0.4f, euler.z);
                position = head + next * Quaternion.Inverse(rotation) * (position - head);
                euler = new Vector3(pitch, euler.y + e.delta.x * 0.4f, euler.z);
            }
            else position += rotation * new Vector3(-e.delta.x, e.delta.y, 0) / view.height * distance * 0.5f;
            // 3項目の変更を、ドラッグ1回につき Undo 1回にまとめる
            gesture = wheel ? "camera-wheel" : "camera-drag" + dragCount;
            sticky = !wheel;
            try
            {
                SetValue(target, "position", new[] { position.x, position.y, position.z });
                SetValue(target, "pitch", new[] { Mathf.DeltaAngle(0, euler.x) });
                SetValue(target, "yaw", new[] { euler.y });
            }
            finally { gesture = null; sticky = false; }
            e.Use();
        }

        void HandleKeys()
        {
            var e = Event.current;
            // 入力欄を操作中は何もしない
            if (e.type != EventType.KeyDown || EditorGUIUtility.editingTextField) return;
            var step = e.shift ? Mathf.Max(1, (int)Math.Round(Project.Fps / 3)) : 1;
            var ctrl = e.control || e.command;
            switch (e.keyCode)
            {
                case KeyCode.Space: Play(!Playing); break;
                case KeyCode.LeftArrow: Seek(Frame - step); break;
                case KeyCode.RightArrow: Seek(Frame + step); break;
                case KeyCode.Home: Seek(Range.start); break;
                case KeyCode.End: Seek(Range.end - 1); break;
                case KeyCode.Delete: DeleteSelection(); break;
                case KeyCode.I when !ctrl: KeySelectedTrack(); break;
                case KeyCode.M when !ctrl: Edit("marker", () => Project.markers.Add(new Marker { frame = Frame, name = "M" + (Project.markers.Count + 1) })); break;
                case KeyCode.D when ctrl: Duplicate(); break;
                case KeyCode.C when ctrl: Copy(); break;
                case KeyCode.X when ctrl: Copy(); DeleteSelection(); break;
                case KeyCode.V when ctrl: Paste(Frame); break;
                default: return;
            }
            e.Use();
            Window.Repaint();
        }
    }
}

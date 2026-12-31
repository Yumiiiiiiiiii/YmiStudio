using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>動画モードの画面と編集操作。StudioWindow の中に IMGUI で描く。</summary>
    public sealed partial class VideoView : IDisposable
    {
        public readonly StudioWindow Window;
        public VideoProject Project { get; private set; }
        public VideoEngine Engine { get; private set; } = new VideoEngine();
        public int Frame { get; private set; }
        public bool Playing { get; private set; }
        public bool AutoKey, Recording;
        public float PlaybackRate = 1;

        readonly List<string> undo = new List<string>(), redo = new List<string>();
        string committed, lastKey = "";
        double lastEdit, playStart, playFrom;
        string gesture;
        bool sticky;
        RenderTexture preview;
        bool previewDirty = true, engineDirty = true;
        string status = "";
        List<GameObject> engineSources = new List<GameObject>();
        public readonly List<object> Selection = new List<object>();
        int targetActor, camera;

        public VideoView(StudioWindow window)
        {
            Window = window;
            var saved = window.VideoJson;
            if (!string.IsNullOrEmpty(saved)) Project = VideoProject.Parse(saved);
            if (Project == null || Project.baseState == null || Project.baseState.actors.Count == 0) NewFromPhoto();
            committed = JsonUtility.ToJson(Project);
            EditorApplication.update += Update;
        }

        public void Dispose()
        {
            EditorApplication.update -= Update;
            PlayAudio(false);
            if (clip != null) UnityEngine.Object.DestroyImmediate(clip);
            if (preview != null) RenderTexture.ReleaseTemporary(preview);
            preview = null;
            Engine.Dispose();
        }

        // ---------------- プロジェクト ----------------

        /// <summary>今の写真の状態(衣装・表情・ポーズ・カメラ・背景・光)から始める。</summary>
        public void NewFromPhoto()
        {
            var photo = Window.Session;
            Window.Prepare();
            var p = new VideoProject { title = "新しい動画", baseState = photo.State.Clone() };
            var c = p.baseState.camera;
            if (photo.Camera != null)
            {
                c.position = photo.Camera.transform.position;
                c.euler = photo.Camera.transform.eulerAngles;
            }
            c.free = true;
            // 写真の構図がそのまま入るように、出力の縦横比は写真に合わせる
            var photoAspect = Window.PhotoAspect;
            if (photoAspect >= 1) { p.output.width = 1920; p.output.height = Mathf.RoundToInt(1920 / photoAspect / 2) * 2; }
            else { p.output.height = 1920; p.output.width = Mathf.RoundToInt(1920 * photoAspect / 2) * 2; }
            for (int i = 0; i < Mathf.Max(1, Window.VideoSources.Count) && i < p.baseState.actors.Count; i++)
            {
                var a = p.baseState.actors[i];
                var clip = new Clip { actor = i, start = 0, length = p.frames, blend = 0, mirror = a.mirror, id = a.poseId };
                if (a.poseId == "user") { clip.kind = "user"; clip.userPose = a.userPose; }
                else if (a.poseId == "clip") { clip.kind = "anim"; clip.id = a.clipPath; clip.offset = a.clipTime; clip.speed = 0; }
                else if (a.poseId == Mmd.MmdPlayer.PoseId) { clip.kind = a.poseId; clip.id = a.clipPath; clip.mmd = Copied(a.mmd); }
                p.clips.Add(clip);
            }
            foreach (var s in Window.VideoSources) p.sources.Add(GlobalObjectId.GetGlobalObjectIdSlow(s).ToString());
            Replace(p);
        }

        public void Replace(VideoProject p)
        {
            if (Project != null && committed != null) { undo.Add(committed); redo.Clear(); }
            Project = p;
            Selection.Clear();
            Frame = 0;
            Commit();
        }

        void Commit()
        {
            committed = JsonUtility.ToJson(Project);
            Window.VideoJson = committed;
            engineDirty = previewDirty = true;
            Window.Repaint();
        }

        /// <summary>変更はすべてここを通す。同じ key の連続操作は1回のUndoにまとめる。</summary>
        public void Edit(string key, Action change)
        {
            var now = EditorApplication.timeSinceStartup;
            if (gesture != null) key = gesture;
            if (key != lastKey || (!sticky && now - lastEdit > 0.8))
            {
                undo.Add(committed);
                if (undo.Count > 100) undo.RemoveAt(0);
                redo.Clear();
            }
            lastKey = key; lastEdit = now;
            change();
            Commit();
        }

        public bool CanUndo => undo.Count > 0;
        public bool CanRedo => redo.Count > 0;
        public void Undo() => Step(undo, redo);
        public void Redo() => Step(redo, undo);

        void Step(List<string> from, List<string> to)
        {
            if (from.Count == 0) return;
            Playing = false;
            PlayAudio(false);
            to.Add(committed);
            var json = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            Project = VideoProject.Parse(json);
            Selection.Clear();
            lastKey = "";
            Commit();
        }

        static string ProjectFolder => Path.Combine(UserStore.Root, "videos");

        public void Save(string path = null)
        {
            if (path == null)
            {
                Directory.CreateDirectory(ProjectFolder);
                path = EditorUtility.SaveFilePanel("動画を保存", ProjectFolder, Project.title, "json");
            }
            if (string.IsNullOrEmpty(path)) return;
            // 書き込み中に落ちても前の保存が壊れないように、別名で書いてから置き換える
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(Project, true));
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
            status = "保存しました: " + path;
        }

        public bool Load(string path = null)
        {
            if (path == null) path = EditorUtility.OpenFilePanel("動画を読み込む", ProjectFolder, "json");
            if (string.IsNullOrEmpty(path)) return false;
            VideoProject p = null;
            try { p = VideoProject.Parse(File.ReadAllText(path)); }
            catch (Exception e) { Debug.LogWarning("[Ymi Video Studio] " + e.Message); }
            if (p?.baseState == null || p.baseState.actors.Count == 0) { status = "読み込めないファイルです。"; return false; }
            var found = p.sources.Select(s => GlobalObjectId.TryParse(s, out var id) ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as GameObject : null)
                .Where(g => g != null).ToList();
            if (found.Count > 0) Window.UseAvatars(found);
            Replace(p);
            status = found.Count < p.sources.Count ? "読み込みました(一部のアバターは見つかりません)。" : "読み込みました。";
            return true;
        }

        // ---------------- 評価と再生 ----------------

        static T Copied<T>(T value) => JsonUtility.FromJson<T>(JsonUtility.ToJson(value));

        /// <summary>間引きやテンプレートで消えた項目を選択から外す。</summary>
        void PruneSelection() => Selection.RemoveAll(o => !(
            o is Key k ? Project.tracks.Any(t => t.keys.Contains(k)) :
            o is Clip c ? Project.clips.Contains(c) :
            o is ContactSpan s ? Project.contacts.Contains(s) :
            o is Cut u ? Project.cuts.Contains(u) :
            o is Marker m && Project.markers.Contains(m)));

        void Sync()
        {
            var sources = Window.VideoRenderSources;
            if (!engineDirty && sources.SequenceEqual(engineSources)) return;
            if (engineSources.Count > 0 && !sources.SequenceEqual(engineSources)) Project.exposure = Vector2.zero;
            engineSources = sources;
            // 後からアバターを足した場合は、写真の状態を引き継いで人数を合わせる
            var photo = Window.Session.State.actors;
            while (Project.baseState.actors.Count < sources.Count && photo.Count > 0)
                Project.baseState.actors.Add(Copied(photo[Mathf.Min(Project.baseState.actors.Count, photo.Count - 1)]));
            Engine.SetProject(Project, sources);
            Engine.Session.Mirrors.Clear();
            foreach (var pair in Window.Session.Mirrors) Engine.Session.Mirrors[pair.Key] = pair.Value;
            // EXの出力中は、計測や書き出しの操作でも実行中のアバターを書き換えない
            Engine.Prepared = info => { if (!RenderQueue.Jobs.Any(j => j.HoldsRuntime)) Window.ApplyVideoRuntime(info); };
            engineDirty = false;
            previewDirty = true;
        }

        public void Seek(double frame)
        {
            var next = Mathf.Clamp((int)frame, 0, Project.frames - 1);
            if (next == Frame) return;
            Frame = next;
            previewDirty = true;
            Window.Repaint();
        }

        public void Play(bool on)
        {
            Playing = on;
            if (on)
            {
                var (start, end) = Range;
                if (Frame >= end - 1) Frame = start;
                playFrom = Frame;
                playStart = EditorApplication.timeSinceStartup;
                PlayAudio(true);
            }
            else
            {
                PlayAudio(false);
                if (Recording) FinishRecording();
            }
        }

        (int start, int end) Range => Project.loopEnd > Project.loopStart ? (Project.loopStart, Mathf.Min(Project.loopEnd, Project.frames)) : (0, Project.frames);

        bool Loop => Project.loopEnd > Project.loopStart;

        void Update()
        {
            if (!Window.VideoMode) return;
            if (Playing)
            {
                var (start, end) = Range;
                var next = playFrom + (EditorApplication.timeSinceStartup - playStart) * Project.Fps * PlaybackRate;
                if (next >= end)
                {
                    if (Loop) { playFrom = start; playStart = EditorApplication.timeSinceStartup; next = start; PlayAudio(true); }
                    else { next = end - 1; Play(false); }
                }
                // 再生位置が音声の開始を越えたら鳴らし始める
                var before = Project.Time(Frame);
                Seek(next);
                if (Playing && Project.audio.Any(a => !a.mute && a.start > before && a.start <= Project.Time(Frame))) PlayAudio(true);
            }
            // EXに接続中は実行中のアバターが変化するので、止まっていても描き直す
            if (Window.ExConnected && EditorApplication.timeSinceStartup > nextLive && !RenderQueue.Busy)
            {
                nextLive = EditorApplication.timeSinceStartup + 0.2;
                previewDirty = true;
            }
            if (previewDirty) DrawPreview();
        }

        double nextLive;

        void DrawPreview()
        {
            if (Window.VideoSources.Count == 0) return;
            // EXの出力中はアバターの状態を書き換えない
            if (RenderQueue.Jobs.Any(j => j.HoldsRuntime)) return;
            try
            {
                Sync();
                // 物理の焼き込みは画面を固めないように少しずつ
                var complete = Engine.BakeTo(Project.Time(Frame), 40);
                var o = Project.output;
                var scale = (Playing ? 560f : 900f) / Mathf.Max(o.width, o.height);
                var image = Engine.RenderFrame(Frame, Mathf.RoundToInt(o.width * scale), Mathf.RoundToInt(o.height * scale), CaptureMode.Full, !Playing);
                if (preview != null) RenderTexture.ReleaseTemporary(preview);
                preview = image;
                previewDirty = !complete;
                status = complete ? status.StartsWith("揺れ物を計算中") ? "" : status : $"揺れ物を計算中 {Engine.BakedSeconds:0.0}秒まで";
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                status = "プレビューに失敗: " + e.Message;
                previewDirty = false;
                Playing = false;
            }
            Window.Repaint();
        }

        /// <summary>プレビューを今すぐ描き直す(テスト・MCPからの確認用)。</summary>
        public RenderTexture Refresh() { previewDirty = true; DrawPreview(); return preview; }

        // ---------------- キーと値 ----------------

        public float[] Current(string target, Channel channel)
        {
            var info = Evaluator.Evaluate(Project, Frame);
            var actor = target.StartsWith("actor") ? int.Parse(target.Substring(5)) : 0;
            // 時間の速さはキーが無ければ等速
            if (channel.name == "speed" && !(Project.Find(target, channel.name)?.keys.Count > 0)) return new[] { 1f };
            if (channel.group == "fx") return new[] { info.Fx(channel.name) };
            var state = target.StartsWith("camera") && info.camera != int.Parse(target.Substring(6)) && info.previousCameraState != null ? info.previousCameraState : info.state;
            return channel.get(state, actor);
        }

        public string CurrentText(string target, Channel channel) =>
            channel.getText(Evaluator.Evaluate(Project, Frame).state, int.Parse(target.Substring(5)));

        /// <summary>現在のフレームにキーを打つ。</summary>
        public void AddKey(string target, string name, float[] value = null, string text = null)
        {
            var channel = Channels.Get(target, name);
            if (channel == null) return;
            if (channel.text) text = text ?? CurrentText(target, channel);
            else value = value ?? Current(target, channel);
            Edit("key-" + target + name + Frame, () =>
            {
                // 風を入れても揺れ物がオフのままでは何も起きないので、一緒にオンにする
                if (name == "windStrength" && value != null && value[0] > 0)
                    foreach (var a in Project.baseState.actors) a.physics.enabled = true;
                var track = Project.Get(target, name);
                if (track.locked) return;
                if (channel.angle && value != null && track.keys.Count > 0)
                {
                    var i = Mathf.Max(0, Curves.IndexAt(track.keys, Frame));
                    if (Mathf.Abs(value[0] - track.keys[i].v[0]) < 360) value[0] = Curves.Unwrap(track.keys[i].v[0], value[0]);
                }
                var existing = track.keys.FirstOrDefault(k => k.frame == Frame);
                Curves.Set(track.keys, Frame, value, text ?? "", existing?.interp ?? (channel.discrete ? Interp.Constant : Interp.Smooth));
            });
        }

        /// <summary>値の変更。キーがある項目と Auto Key・収録中はキー、それ以外は基準の値を変える。</summary>
        public void SetValue(string target, string name, float[] value, string text = null)
        {
            var channel = Channels.Get(target, name);
            if (channel == null) return;
            var keyed = Project.Find(target, name)?.keys.Count > 0 || AutoKey || Recording || channel.group == "fx"
                || (target.StartsWith("camera") && target != "camera0");
            if (keyed) { AddKey(target, name, value, text); return; }
            var actor = target.StartsWith("actor") ? int.Parse(target.Substring(5)) : 0;
            Edit("value-" + target + name, () =>
            {
                if (channel.text) channel.setText(Project.baseState, actor, text);
                else channel.set(Project.baseState, actor, value);
                if (channel.group == "light" || channel.group == "env" || channel.group == "post") Project.exposure = Vector2.zero;
            });
        }

        /// <summary>EXメニューの操作を今のフレームに記録する。最初の記録では先頭に直前の値を打つ。</summary>
        public void RecordEx(int actor, string name, float before, float value, bool continuous)
        {
            var target = "actor" + actor;
            var channel = (continuous ? "ex:" : "exb:") + name;
            Edit("ex-record-" + channel + Frame, () =>
            {
                var track = Project.Get(target, channel);
                if (track.locked) return;
                var interp = continuous ? Interp.Linear : Interp.Constant;
                if (track.keys.Count == 0 && Frame > 0) Curves.Set(track.keys, 0, new[] { before }, "", Interp.Constant);
                Curves.Set(track.keys, Frame, new[] { value }, "", interp);
            });
        }

        void FinishRecording()
        {
            Recording = false;
            var removed = 0;
            Edit("record-reduce", () =>
            {
                foreach (var t in Project.tracks.Where(t => !t.locked && t.keys.Count > 3 && t.keys[0].v != null))
                {
                    var channel = Channels.Get(t.target, t.channel);
                    if (channel == null || channel.discrete) continue;
                    var reduced = Curves.Reduce(t.keys, ReduceTolerance);
                    removed += t.keys.Count - reduced.Count;
                    t.keys = reduced;
                }
            });
            status = $"収録を終了しました(間引いたキー {removed})。";
        }

        public float ReduceTolerance = 0.01f;

        // ---------------- 内蔵コンテンツの追加 ----------------

        (Subject subject, float[] heights, float[] legs) Measure()
        {
            Sync();
            Engine.Prepare(Frame);
            Engine.Session.Solve();
            var rigs = Engine.Session.Rigs;
            var actors = Engine.Session.State.actors;
            var heights = new float[2]; var legs = new float[2];
            var subject = new Subject();
            for (int i = 0; i < rigs.Count && i < actors.Count; i++)
            {
                var scale = actors[i].scale;
                if (i < 2) { heights[i] = rigs[i].Height * scale; legs[i] = rigs[i].LegLength * scale; }
                subject.height = Mathf.Max(subject.height, rigs[i].Height * scale);
                subject.center += Project.baseState.actors[i].position;
            }
            if (rigs.Count > 0) subject.center /= rigs.Count;
            subject.center.y = 0;
            if (rigs.Count > 1) subject.width = Mathf.Abs(Project.baseState.actors[0].position.x - Project.baseState.actors[1].position.x);
            else { heights[1] = heights[0]; legs[1] = legs[0]; subject.facing = Project.baseState.actors[0].yaw; }
            return (subject, heights, legs);
        }

        public void AddMotion(int actor, string id) => Edit("motion", () => Content.AddMotion(Project, actor, id, Frame));

        public void AddDuo(string id)
        {
            if (Project.baseState.actors.Count < 2 || Window.VideoSources.Count < 2) { status = "2人目のアバターを選んでください。"; return; }
            var (_, heights, legs) = Measure();
            Edit("duo", () => DuoMotions.Add(Project, DuoMotions.Get(id), Frame, heights, legs));
        }

        public void AddCameraMove(string id, float seconds = 0)
        {
            var (subject, _, _) = Measure();
            var move = Content.Move(id);
            Edit("move", () => Content.AddMove(Project, camera, move, Frame, Project.Frame(seconds > 0 ? seconds : move.length), subject));
        }

        public void ApplyTemplate(string id)
        {
            var template = Content.Templates.First(t => t.id == id);
            if (template.pair && Window.VideoSources.Count < 2) { status = "このテンプレートは2人用です。"; return; }
            var (subject, heights, legs) = Measure();
            Edit("template", () =>
            {
                Content.ApplyTemplate(Project, template, subject, heights, legs);
                Project.exposure = Vector2.zero;
                Selection.Clear();
            });
            Frame = 0;
        }

        // ---------------- 出力 ----------------

        public RenderJob Enqueue(string folder = null)
        {
            var o = Project.output;
            o.Sanitize();
            folder = Path.GetFullPath(!string.IsNullOrEmpty(folder) ? folder : string.IsNullOrEmpty(o.folder) ? Path.Combine(UserStore.Root, "videos", "out") : o.folder);
            Directory.CreateDirectory(folder);
            // 後でウィンドウを閉じても出力できるように、今の写し元を控える
            var mirrors = Window.Session.Mirrors.ToArray();
            var window = Window;
            var originals = window.VideoSources;
            // EXキーのあるアバターは、全員が接続されていないと操作が抜けたまま出力される
            var exActors = Project.tracks.Where(t => !t.muted && (t.channel.StartsWith("ex:") || t.channel.StartsWith("exb:")))
                .Select(t => int.Parse(t.target.Substring(5))).Where(i => i < originals.Count).Distinct().ToArray();
            var job = new RenderJob
            {
                project = Project.Clone(),
                sources = Window.VideoRenderSources,
                output = RenderJob.FreePath(folder, o.name, FFmpeg.Extension(o)),
                Prepared = Window.ApplyVideoRuntime,
                SessionReady = s =>
                {
                    foreach (var pair in mirrors) s.Mirrors[pair.Key] = pair.Value;
                    if (window != null && window.Session != null) foreach (var pair in window.Session.Mirrors) s.Mirrors[pair.Key] = pair.Value;
                },
                ExSources = () => window != null && window.ExConnected && exActors.All(i => window.RuntimeOf(i) != null) && window.VideoSources.SequenceEqual(originals) ? window.VideoRenderSources : null,
            };
            Playing = false;
            RenderQueue.Add(job);
            return job;
        }

        public void ExportClip()
        {
            Sync();
            var path = ClipExport.Export(Engine, targetActor, Project.title + "_" + (char)('A' + targetActor));
            previewDirty = true;
            status = path == null ? "書き出せませんでした。" : "AnimationClipを書き出しました: " + path;
        }

        // ---------------- 音声の試聴 ----------------

        AudioClip clip;

        void PlayAudio(bool on)
        {
            var type = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");
            if (type == null) return;
            type.GetMethod("StopAllPreviewClips")?.Invoke(null, null);
            if (!on || PlaybackRate != 1) return;
            var now = Project.Time(Frame);
            var item = Project.audio.LastOrDefault(a => !a.mute && a.start <= now && (a.loop && a.length <= 0 || a.start + VideoAudio.Duration(a) > now));
            if (item == null) return;
            var samples = VideoAudio.Samples(item.path);
            if (samples.Length == 0) return;
            if (clip != null) UnityEngine.Object.DestroyImmediate(clip);
            clip = AudioClip.Create("preview", samples.Length, 1, VideoAudio.Rate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData(samples, 0);
            var at = Mathf.Clamp((int)((Project.Time(Frame) - item.start + item.trim) * VideoAudio.Rate), 0, samples.Length - 1);
            type.GetMethod("PlayPreviewClip")?.Invoke(null, new object[] { clip, at, item.loop });
        }
    }
}

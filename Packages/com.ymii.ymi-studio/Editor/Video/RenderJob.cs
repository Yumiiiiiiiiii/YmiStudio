using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;

namespace Ymi.PhotoStudio
{
    public enum JobState { Waiting, Running, Paused, Done, Failed, Cancelled }

    [Serializable]
    public class JobManifest
    {
        public string hash;
        public List<int> done = new List<int>();
    }

    /// <summary>
    /// 1本の出力。映像は区間ごとのファイルに書き、最後に無劣化で連結して音声を1回だけ載せる。
    /// 中断しても、同じ設定なら完了した区間を飛ばして再開できる。
    /// </summary>
    public sealed class RenderJob : IDisposable
    {
        public VideoProject project;
        public List<GameObject> sources = new List<GameObject>();
        public string output;               // ファイル、または連番のフォルダ
        public JobState State = JobState.Waiting;
        public readonly List<string> Log = new List<string>();
        public int Frame { get; private set; }
        public int Total { get; private set; }
        public double FramesPerSecond { get; private set; }
        public double ElapsedSeconds => watch.Elapsed.TotalSeconds;
        public double Remaining => FramesPerSecond > 0 ? (Total - Frame) / FramesPerSecond : -1;
        public long PeakMemory, PeakGraphics;
        public string Verification = "";
        /// <summary>Play Mode で出力するときの、EX値の反映。</summary>
        public Action<FrameInfo> Prepared;
        public Action<StudioSession> SessionReady;
        /// <summary>EXに接続中の撮影対象を返す(未接続なら null)。EXの操作を含む出力は、開始時点の接続先を使う。</summary>
        public Func<List<GameObject>> ExSources;
        public bool HoldsRuntime => realtime && (State == JobState.Running || State == JobState.Paused);
        int preroll;
        string key;

        VideoEngine engine;
        FrameWriter writer;
        Texture2D readback;
        Process tool;
        readonly StringBuilder toolLog = new StringBuilder();
        readonly Stopwatch watch = new Stopwatch();
        readonly List<string> segments = new List<string>();
        JobManifest manifest;
        string work;
        int segment = -1, segmentLength, width, height, first, rendered, steppedFrame = -1, waitingSince;
        int stage;                          // 0:準備 1:物理 2:フレーム 3:区間の確定待ち 4:連結 5:検証
        bool realtime, wasPaused;
        string verifyFile, probeText;
        readonly StringBuilder toolOutput = new StringBuilder();

        OutputSettings Settings => project.output;

        public static string Describe(VideoProject p) =>
            $"{p.title} {p.output.width}x{p.output.height} {p.output.fpsNum / (double)p.output.fpsDen:0.###}fps {p.output.format}/{p.output.codec}/{p.output.encoder}";

        /// <summary>既存のファイルは上書きせず、番号を付けた名前にする。</summary>
        public static string FreePath(string folder, string name, string extension)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Trim(' ', '.');
            if (name.Length == 0) name = "video";
            if (extension.IndexOfAny(new[] { '/', '\\', ':' }) >= 0) throw new ArgumentException("拡張子が不正です。");
            var path = Path.Combine(folder, name + extension);
            // 順番待ちの出力先とも重ならないようにする
            bool Taken(string p) => File.Exists(p) || Directory.Exists(p) || Directory.Exists(p + ".work")
                || RenderQueue.Jobs.Any(j => j.output != null && string.Equals(Path.GetFullPath(j.output), Path.GetFullPath(p), StringComparison.OrdinalIgnoreCase));
            for (int n = 2; Taken(path); n++)
                path = Path.Combine(folder, $"{name}_{n}{extension}");
            return path;
        }

        void Say(string message)
        {
            Log.Add($"{DateTime.Now:HH:mm:ss} {message}");
            if (Log.Count > 200) Log.RemoveAt(0);
        }

        void Fail(string message)
        {
            Say(message);
            State = JobState.Failed;
            Release();
        }

        static string Hash(string text)
        {
            unchecked
            {
                ulong h = 14695981039346656037;
                foreach (var c in text) h = (h ^ c) * 1099511628211;
                return h.ToString("x16");
            }
        }

        public static long FreeSpace(string path)
        {
            // ネットワーク上の場所などは調べられないので、制限しない
            try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))).AvailableFreeSpace; }
            catch (Exception) { return long.MaxValue; }
        }

        void Begin()
        {
            project = project.Clone();
            var s = Settings;
            var error = FFmpeg.Validate(s);
            if (error != null) { Fail(error); return; }
            if (sources.All(x => x == null)) { Fail("アバターがありません。"); return; }
            var ex = project.tracks.Any(t => !t.muted && (t.channel.StartsWith("ex:") || t.channel.StartsWith("exb:")));
            if (ex)
            {
                // 追加した後に接続し直した場合があるので、今の接続先を取り直す
                var live = Application.isPlaying ? ExSources?.Invoke() : null;
                if (live == null) { Fail("EXの操作を含むため、Play Modeで接続してから出力してください(追加時と同じアバターが必要です)。"); return; }
                sources = live;
            }
            // 出力のfpsに合わせて時間軸を換算する(秒で見た動きは変わらない)
            if (s.fpsNum != project.fpsNum || s.fpsDen != project.fpsDen) project.SetFps(s.fpsNum, s.fpsDen);
            first = Mathf.Clamp(s.start, 0, project.frames - 1);
            var last = s.end > 0 ? Mathf.Min(s.end, project.frames) : project.frames;
            Total = Mathf.Max(1, last - first);
            width = s.width; height = s.height;
            var even = !FFmpeg.IsSequence(s) && s.format != "gif";
            if (even) { width &= ~1; height &= ~1; }
            segmentLength = Mathf.Max(1, Mathf.RoundToInt((float)(project.Fps * 5)));

            // 連番も作業フォルダに書き、完成してから出力先の名前にする
            work = output + ".work";
            Directory.CreateDirectory(work);
            var free = FreeSpace(work);
            var estimate = FFmpeg.IsSequence(s) || s.format == "gif" ? (long)width * height * 3 * Total : (long)width * height * Total / 6;
            if (free < Math.Min(estimate, 50L << 30)) { Fail($"空き容量が足りません(空き {free >> 30}GB / 目安 {estimate >> 30}GB)。"); return; }

            // ジョブの内容は追加した時点の写しで変わらないので、判定は最初の1回だけ計算する。
            // (描画中に露出などが書き込まれるため、やり直しのたびに計算すると一致しなくなる)
            if (key == null)
                key = Hash(JsonUtility.ToJson(project) + Mmd.MmdPlayer.FileStamps(project) + width + "x" + height + string.Join(",", sources.Select(x => x != null ? GlobalObjectId.GetGlobalObjectIdSlow(x).ToString() : "")));
            var manifestPath = Path.Combine(work, "manifest.json");
            manifest = File.Exists(manifestPath) ? JsonUtility.FromJson<JobManifest>(File.ReadAllText(manifestPath)) : null;
            if (manifest == null || manifest.hash != key)
            {
                // 内容が変わったら、自分の作業フォルダに残った連番は作り直す
                if (manifest != null) foreach (var old in Directory.GetFiles(work, "frame_*.png")) File.Delete(old);
                manifest = new JobManifest { hash = key };
                File.WriteAllText(manifestPath, JsonUtility.ToJson(manifest));
            }
            else Say($"前回の続きから再開します(完了区間 {manifest.done.Count})。");

            engine = new VideoEngine();
            engine.SetProject(project, sources);
            engine.Prepared = Prepared;
            SessionReady?.Invoke(engine.Session);
            readback = new Texture2D(width, height, TextureFormat.RGBA32, false, false) { hideFlags = HideFlags.HideAndDontSave };
            realtime = ex;
            if (realtime)
            {
                // 書き出し待ちの間にゲームが進まないよう一時停止し、1フレームずつ送る
                wasPaused = EditorApplication.isPaused;
                EditorApplication.isPaused = true;
                steppedFrame = -1;
                preroll = Mathf.RoundToInt((float)project.Fps);
                Time.captureDeltaTime = (float)(1 / project.Fps);
                Say("Play Mode: 映像1フレームにつきゲーム内1フレームを進めます。");
            }
            Frame = 0; stage = 1;
            watch.Restart();
            Say("開始: " + Describe(project));
        }

        string SegmentPath(int index) => Path.Combine(work, $"part_{index:00000}.{Settings.format}");

        /// <summary>少し進める。EditorApplication.update から呼ぶ。</summary>
        public void Tick(double budgetMs = 80)
        {
            if (State == JobState.Waiting) { State = JobState.Running; stage = 0; }
            if (State != JobState.Running) return;
            try
            {
                if (stage == 0) Begin();
                if (State != JobState.Running) return;
                if (stage == 1)
                {
                    if (!engine.BakeTo(project.Time(first + Total), budgetMs)) return;
                    stage = 2;
                }
                if (stage == 2) RenderFrames(budgetMs);
                if (stage == 3 && State == JobState.Running) FinishSegment();
                if (stage == 4 && State == JobState.Running) Concat();
                if (stage == 5 && State == JobState.Running) Verify();
                PeakMemory = Math.Max(PeakMemory, Profiler.GetTotalReservedMemoryLong());
                PeakGraphics = Math.Max(PeakGraphics, Profiler.GetAllocatedMemoryForGraphicsDriver());
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogException(e);
                Fail("失敗: " + e.Message);
            }
        }

        void RenderFrames(double budgetMs)
        {
            var s = Settings;
            var slice = Stopwatch.StartNew();
            var sequence = FFmpeg.IsSequence(s) || s.format == "gif";
            while (Frame < Total)
            {
                if (slice.Elapsed.TotalMilliseconds > budgetMs) return;
                var index = Frame / segmentLength;
                var skip = sequence ? File.Exists(FramePath(Frame)) : manifest.done.Contains(index);
                if (realtime)
                {
                    // Animatorは実時間で遷移するので、前のフレームを描いてからゲームが1フレーム進むのを待つ
                    if (Time.frameCount == steppedFrame)
                    {
                        if (++waitingSince > 600) Fail("Play Mode が進みません。");
                        EditorApplication.QueuePlayerLoopUpdate();
                        return;
                    }
                    waitingSince = 0;
                    if (!Application.isPlaying) { Fail("Play Mode が終了しました。"); return; }
                    var live = ExSources?.Invoke();
                    if (live == null || !live.SequenceEqual(sources)) { Fail("EXの接続が切れました。接続し直して再試行してください。"); return; }
                    // 直前のプレビューの状態が残らないように、先頭の値でAnimatorを落ち着かせる
                    if (preroll > 0) { preroll--; engine.Prepare(first); engine.Session.Apply(width / (float)height); Advance(); return; }
                }

                if (skip)
                {
                    if (realtime) { engine.Prepare(first + Frame); engine.Session.Apply(width / (float)height); Advance(); }
                    Frame++;
                    if (!sequence && (Frame % segmentLength == 0 || Frame == Total)) segments.Add(SegmentPath(index));
                    if (realtime) return;
                    continue;
                }

                if (!sequence && writer == null)
                {
                    segment = index;
                    writer = new FrameWriter(FFmpeg.EncodeArgs(s, width, height, Partial(index)));
                }
                if (writer != null)
                {
                    if (writer.Failure != null) { Fail(writer.Failure + "\n" + writer.Log); return; }
                    if (!writer.Ready) return;
                }

                var mode = FFmpeg.HasAlpha(s) ? CaptureMode.Transparent : CaptureMode.Full;
                var image = engine.RenderFrame(first + Frame, width, height, mode, s.supersample, s.motionBlur);
                var previous = RenderTexture.active;
                RenderTexture.active = image;
                readback.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(image);
                if (realtime) Advance();
                rendered++;
                FramesPerSecond = rendered / Math.Max(0.001, watch.Elapsed.TotalSeconds);

                if (sequence)
                {
                    var path = FramePath(Frame);
                    File.WriteAllBytes(path + ".part", readback.EncodeToPNG());
                    File.Move(path + ".part", path);
                }
                else
                {
                    var data = readback.GetRawTextureData<byte>();
                    if (!writer.Pool.TryTake(out var buffer) || buffer.Length != data.Length) buffer = new byte[data.Length];
                    data.CopyTo(buffer);
                    writer.Add(buffer);
                }
                Frame++;
                if (!sequence && (Frame % segmentLength == 0 || Frame == Total)) { writer.Complete(); stage = 3; waitingSince = 0; watchSegment.Restart(); return; }
                if (realtime) return;
            }
            if (s.format == "gif") stage = 4;
            else if (s.format == "png" || s.format == "pngalpha") stage = 5;
            else stage = 4;
        }

        void Advance()
        {
            steppedFrame = Time.frameCount;
            EditorApplication.Step();
        }

        readonly Stopwatch watchSegment = new Stopwatch();
        string FramePath(int frame) => Path.Combine(work, $"frame_{frame:000000}.png");
        string Partial(int index) => Path.Combine(work, $"part_{index:00000}.partial.{Settings.format}");

        void FinishSegment()
        {
            if (!writer.Finished)
            {
                if (watchSegment.Elapsed.TotalMinutes > 10) Fail("FFmpeg の終了待ちが時間切れです。\n" + writer.Log);
                return;
            }
            var code = writer.ExitCode;
            var failure = writer.Failure;
            var log = writer.Log;
            writer.Dispose(); writer = null;
            if (code != 0 || failure != null) { Fail($"区間 {segment} の書き出しに失敗: {failure}\n{log}"); return; }
            var final = SegmentPath(segment);
            if (File.Exists(final)) File.Delete(final);      // 作業フォルダ内の古い区間
            File.Move(Partial(segment), final);
            segments.Add(final);
            manifest.done.Add(segment);
            File.WriteAllText(Path.Combine(work, "manifest.json"), JsonUtility.ToJson(manifest));
            stage = Frame >= Total ? 4 : 2;
        }

        bool ToolDone(out int code)
        {
            code = 0;
            if (!tool.HasExited) return false;
            tool.WaitForExit();
            code = tool.ExitCode;
            tool.Dispose(); tool = null;
            return true;
        }

        void Concat()
        {
            var s = Settings;
            if (tool == null)
            {
                toolLog.Clear();
                string args;
                var temp = Path.Combine(work, "output." + s.format);
                if (s.format == "gif")
                {
                    args = $"-hide_banner -loglevel error -y -framerate {FFmpeg.Rate(s)} -i {FFmpeg.Quote(Path.Combine(work, "frame_%06d.png"))} " +
                        $"-vf \"split[a][b];[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=sierra2_4a\" -loop 0 {FFmpeg.Quote(temp)}";
                }
                else
                {
                    var list = Path.Combine(work, "list.txt");
                    File.WriteAllLines(list, segments.Select(p => "file '" + p.Replace('\\', '/').Replace("'", "'\\''") + "'"), new UTF8Encoding(false));
                    args = VideoAudio.MuxArgs(project, first, Total, list, temp);
                }
                tool = FFmpeg.Start(FFmpeg.Exe, args, false, toolLog);
                Say("連結と音声の合成中");
                return;
            }
            if (!ToolDone(out var code)) return;
            if (code != 0) { Fail("連結に失敗しました。\n" + toolLog); return; }
            verifyFile = Path.Combine(work, "output." + s.format);
            probeText = null;
            stage = 5;
        }

        void Verify()
        {
            var s = Settings;
            if (FFmpeg.IsSequence(s))
            {
                var count = Directory.GetFiles(work, "frame_*.png").Length;
                Verification = $"PNG {count}枚 / 期待 {Total}枚";
                if (count < Total) { Fail("フレームが不足しています。 " + Verification); return; }
                File.Delete(Path.Combine(work, "manifest.json"));
                if (Directory.Exists(output) || File.Exists(output)) output = FreePath(Path.GetDirectoryName(output), Path.GetFileName(output), "");
                Directory.Move(work, output);
                Finish();
                return;
            }
            if (FFmpeg.Probe == null) { Verification = "ffprobe が無いため未検証"; Publish(); return; }
            // 長い動画の検査で画面が固まらないように、別プロセスの終了を待ちながら進める
            if (tool == null)
            {
                toolLog.Clear(); toolOutput.Clear();
                watchSegment.Restart();
                tool = probeText == null
                    ? FFmpeg.Start(FFmpeg.Probe, "-v error -count_frames -show_entries stream=codec_type,codec_name,width,height,r_frame_rate,nb_read_frames,duration,pix_fmt -show_entries format=duration -of default=nw=1 " + FFmpeg.Quote(verifyFile), false, toolLog, toolOutput)
                    : FFmpeg.Start(FFmpeg.Exe, "-v error -i " + FFmpeg.Quote(verifyFile) + " -f null -", false, toolLog);
                return;
            }
            if (!tool.HasExited)
            {
                if (watchSegment.Elapsed.TotalMinutes < 30) return;
                tool.Kill(); tool.Dispose(); tool = null;
                Verification = "検査が時間内に終わらなかったため未検証";
                Publish();
                return;
            }
            ToolDone(out var code);
            if (probeText == null)
            {
                if (code != 0) { Fail("出力の検証に失敗: " + toolLog); return; }
                probeText = toolOutput.ToString();
                return;
            }
            var lines = probeText.Split('\n').Select(l => l.Trim()).ToList();
            var frames = lines.FirstOrDefault(l => l.StartsWith("nb_read_frames=") && !l.EndsWith("N/A"))?.Substring(15) ?? "?";
            var errors = toolLog.ToString().Trim();
            Verification = string.Join(" ", lines.Where(l => l.Length > 0)) + $" / 期待フレーム={Total} / デコードエラー={(code == 0 && errors.Length == 0 ? "なし" : errors)}";
            if (code != 0) { Fail("出力の検証に失敗: " + Verification); return; }
            if (s.format != "gif" && frames != Total.ToString()) { Fail($"フレーム数が一致しません({frames}/{Total})。 {Verification}"); return; }
            Publish();
        }

        /// <summary>検査を通ったファイルを出力先へ移す。同名ができていたら別名にする。</summary>
        void Publish()
        {
            if (File.Exists(output))
                output = FreePath(Path.GetDirectoryName(output), Path.GetFileNameWithoutExtension(output), Path.GetExtension(output));
            File.Move(verifyFile, output);
            // 成功した後は作業ファイルを消す(自分で作ったフォルダだけ)
            if (Directory.Exists(work) && work.EndsWith(".work")) Directory.Delete(work, true);
            Finish();
        }

        void Finish()
        {
            watch.Stop();
            State = JobState.Done;
            Say($"完了 {Total}フレーム / {watch.Elapsed.TotalSeconds:0.0}秒: {output}");
            Say(Verification);
            Release();
        }

        public void Pause() { if (State == JobState.Running) { State = JobState.Paused; watch.Stop(); } }
        public void Resume() { if (State == JobState.Paused) { State = JobState.Running; watch.Start(); } }

        public void Cancel()
        {
            if (State == JobState.Done) return;
            State = JobState.Cancelled;
            Say("取り消しました。完了した区間は残るので、再試行で続きから出力できます。");
            Release();
        }

        /// <summary>失敗・取り消し後のやり直し。完了した区間は使い回す。</summary>
        public void Retry()
        {
            if (State != JobState.Failed && State != JobState.Cancelled) return;
            Release();
            segments.Clear(); stage = 0; rendered = 0; Frame = 0; verifyFile = null;
            State = JobState.Waiting;
        }

        void Release()
        {
            writer?.Dispose(); writer = null;
            if (tool != null) { try { if (!tool.HasExited) tool.Kill(); } catch { } tool.Dispose(); tool = null; }
            if (realtime) { Time.captureDeltaTime = 0; EditorApplication.isPaused = wasPaused; realtime = false; }
            engine?.Dispose(); engine = null;
            if (readback != null) UnityEngine.Object.DestroyImmediate(readback);
            readback = null;
        }

        public void Dispose() => Release();
    }

    /// <summary>順番に実行する。スクリプトの再読み込みや Play Mode の切り替えでは中断する。</summary>
    public static class RenderQueue
    {
        public static readonly List<RenderJob> Jobs = new List<RenderJob>();
        static bool hooked;

        public static void Add(RenderJob job) { Jobs.Add(job); Hook(); }
        public static bool Busy => Jobs.Any(j => j.State == JobState.Running || j.State == JobState.Waiting);

        public static void Move(RenderJob job, int delta)
        {
            var i = Jobs.IndexOf(job);
            var to = Mathf.Clamp(i + delta, 0, Jobs.Count - 1);
            if (i < 0 || i == to) return;
            Jobs.RemoveAt(i); Jobs.Insert(to, job);
        }

        static void Hook()
        {
            if (hooked) return;
            hooked = true;
            EditorApplication.update += Update;
            AssemblyReloadEvents.beforeAssemblyReload += StopAll;
            EditorApplication.quitting += StopAll;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.ExitingPlayMode) StopAll();
            };
        }

        static void StopAll()
        {
            foreach (var j in Jobs) if (j.State == JobState.Running || j.State == JobState.Paused) j.Cancel();
        }

        static void Update()
        {
            var job = Jobs.FirstOrDefault(j => j.State == JobState.Running);
            // 一時停止中のEX出力がアバターとゲーム時間を持っている間は、次を始めない
            if (job == null && !Jobs.Any(j => j.HoldsRuntime)) job = Jobs.FirstOrDefault(j => j.State == JobState.Waiting);
            job?.Tick();
        }
    }
}

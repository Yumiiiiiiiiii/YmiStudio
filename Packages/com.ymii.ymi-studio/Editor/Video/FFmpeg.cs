using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using UnityEditor;

namespace Ymi.PhotoStudio
{
    /// <summary>利用者がインストールした FFmpeg を別プロセスで使う。パッケージには同梱しない。</summary>
    public static class FFmpeg
    {
        const string PathKey = "Ymi.PhotoStudio.ffmpeg";
        public static string CustomPath { get => EditorPrefs.GetString(PathKey, ""); set
        {
            var path = (value ?? "").Trim().Trim('"');
            if (Directory.Exists(path)) path = Path.Combine(path, Path.DirectorySeparatorChar == '\\' ? "ffmpeg.exe" : "ffmpeg");
            EditorPrefs.SetString(PathKey, path);
            encoders.Clear();
        } }

        static string Find(string name)
        {
            var exe = name + (Path.DirectorySeparatorChar == '\\' ? ".exe" : "");
            var custom = CustomPath;
            if (custom.Length > 0)
            {
                var sibling = Path.Combine(Path.GetDirectoryName(custom) ?? "", exe);
                if (File.Exists(sibling)) return sibling;
            }
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                if (dir.Trim().Length == 0) continue;
                var path = Path.Combine(dir.Trim().Trim('"'), exe);
                if (File.Exists(path)) return path;
            }
            return null;
        }

        public static string Exe => Find("ffmpeg");
        public static string Probe => Find("ffprobe");
        public static bool Available => Exe != null;

        public static string Quote(string s) => "\"" + s.Replace("\"", "\\\"") + "\"";

        public static Process Start(string exe, string args, bool stdin, StringBuilder error, StringBuilder output = null)
        {
            var process = new Process
            {
                StartInfo = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = stdin,
                    RedirectStandardError = true, RedirectStandardOutput = true,
                },
            };
            void Keep(StringBuilder b, string line)
            {
                if (b == null || line == null) return;
                lock (b) { b.AppendLine(line); if (b.Length > 20000) b.Remove(0, b.Length - 10000); }
            }
            // 出力を読み続けないとパイプが詰まって止まる
            process.ErrorDataReceived += (_, e) => Keep(error, e.Data);
            process.OutputDataReceived += (_, e) => Keep(output, e.Data);
            process.Start();
            process.BeginErrorReadLine();
            process.BeginOutputReadLine();
            return process;
        }

        public static (int code, string output, string error) Run(string exe, string args, int timeoutMs = 60000)
        {
            var error = new StringBuilder(); var output = new StringBuilder();
            using (var p = Start(exe, args, false, error, output))
            {
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return (-1, output.ToString(), "時間切れ\n" + error); }
                p.WaitForExit();
                return (p.ExitCode, output.ToString(), error.ToString());
            }
        }

        static readonly Dictionary<string, bool> encoders = new Dictionary<string, bool>();

        /// <summary>実際に短く書き出して、使えるエンコーダーだけを true にする。</summary>
        public static bool Works(string encoder)
        {
            if (Exe == null) return false;
            if (!encoders.TryGetValue(encoder, out var ok))
                encoders[encoder] = ok = Run(Exe, $"-hide_banner -loglevel error -f lavfi -i color=s=640x360:d=0.2 -c:v {encoder} -f null -", 20000).code == 0;
            return ok;
        }

        public static string Encoder(OutputSettings s)
        {
            switch (s.codec)
            {
                case "h264": return s.encoder == "cpu" ? "libx264" : "h264_" + s.encoder;
                case "hevc": return s.encoder == "cpu" ? "libx265" : "hevc_" + s.encoder;
                case "av1": return s.encoder == "cpu" ? "libsvtav1" : "av1_" + s.encoder;
                case "vp9": return "libvpx-vp9";
                case "prores": return "prores_ks";
                default: return s.codec;
            }
        }

        public static bool IsSequence(OutputSettings s) => s.format == "png" || s.format == "pngalpha";
        public static bool HasAlpha(OutputSettings s) => s.format == "pngalpha" || (s.format == "mov" && s.codec == "prores" && s.encoder == "alpha") || (s.format == "webm" && s.encoder == "alpha");

        /// <summary>使えない組み合わせは理由を返す。使えるなら null。</summary>
        public static string Validate(OutputSettings s)
        {
            if (s.width < 16 || s.height < 16 || s.width > 8192 || s.height > 8192) return "解像度は16〜8192です。";
            if (s.fpsNum <= 0 || s.fpsDen <= 0 || s.fpsNum / (double)s.fpsDen > 240) return "フレームレートが範囲外です。";
            if (!s.Safe) return "出力の形式・コーデック・エンコーダーの指定が不正です。";
            if (IsSequence(s)) return null;
            if (Exe == null) return "FFmpeg が見つかりません。出力設定で ffmpeg の場所を指定してください。PNG連番は FFmpeg なしで出力できます。";
            if (s.format == "gif") return null;
            var codecs = s.format == "webm" ? new[] { "vp9", "av1" } : s.format == "mov" ? new[] { "h264", "hevc", "prores" } : new[] { "h264", "hevc", "av1" };
            if (!codecs.Contains(s.codec)) return $"{s.format} では {s.codec} を使えません。";
            if (s.encoder == "alpha") return HasAlpha(s) ? null : "透過は MOV(ProRes) と WebM(VP9) だけです。";
            if (s.codec == "vp9" || s.codec == "prores") { if (s.encoder != "cpu") return s.codec + " はCPUエンコードだけです。"; }
            var encoder = Encoder(s);
            if (!Works(encoder)) return $"このPCでは {encoder} を使えません。";
            if (s.tenBit && s.codec == "h264" && s.encoder != "cpu") return "H.264の10bitはCPUだけです。";
            if (s.codec == "h264" && s.encoder != "cpu" && (s.width > 4096 || s.height > 4096)) return "H.264のGPUエンコードは4096までです。HEVCかCPUを使ってください。";
            return null;
        }

        public static string Extension(OutputSettings s) => IsSequence(s) ? "" : "." + s.format;

        public static string Rate(OutputSettings s) => s.fpsDen == 1 ? s.fpsNum.ToString() : $"{s.fpsNum}/{s.fpsDen}";

        static string CodecArgs(OutputSettings s)
        {
            var q = s.quality.ToString(CultureInfo.InvariantCulture);
            var rate = s.bitrate > 0 ? $"-b:v {s.bitrate}M -maxrate {s.bitrate * 3 / 2}M -bufsize {s.bitrate * 2}M" : null;
            if (s.codec == "prores")
                return HasAlpha(s) ? "-c:v prores_ks -profile:v 4444 -pix_fmt yuva444p10le" : "-c:v prores_ks -profile:v 3 -pix_fmt yuv422p10le";
            var pixel = HasAlpha(s) ? "yuva420p" : s.tenBit ? (s.encoder == "cpu" || s.encoder == "alpha" ? "yuv420p10le" : "p010le") : "yuv420p";
            var gop = $"-g {Math.Max(1, s.gop)}";
            var encoder = Encoder(s);
            string quality;
            switch (s.encoder)
            {
                case "nvenc": quality = "-preset p5 " + (rate ?? $"-rc vbr -cq {q} -b:v 0"); break;
                case "qsv": quality = rate ?? $"-global_quality {q}"; break;
                case "amf": quality = rate ?? $"-rc cqp -qp_i {q} -qp_p {q}"; break;
                default:
                    quality = s.codec == "vp9" ? (rate ?? $"-crf {q} -b:v 0") + " -row-mt 1 -deadline good -cpu-used 2"
                        : rate ?? $"-crf {q}";
                    if (s.codec == "h264" || s.codec == "hevc") quality += " -preset medium";
                    break;
            }
            var tag = s.codec == "hevc" && s.format != "webm" ? " -tag:v hvc1" : "";
            return $"-c:v {encoder} {quality} -pix_fmt {pixel} {gop}{tag}";
        }

        /// <summary>標準入力の RGBA(下から上の行順)を1本の映像にする引数。</summary>
        public static string EncodeArgs(OutputSettings s, int width, int height, string output)
        {
            var range = "scale=out_color_matrix=bt709:out_range=tv";
            var filter = HasAlpha(s) ? "vflip" : "vflip," + range;
            return $"-hide_banner -loglevel error -y -f rawvideo -pix_fmt rgba -s {width}x{height} -framerate {Rate(s)} -i - " +
                $"-vf \"{filter}\" {CodecArgs(s)} -color_primaries bt709 -color_trc bt709 -colorspace bt709 -an {Quote(output)}";
        }
    }

    /// <summary>フレームを別スレッドで FFmpeg に渡す。順番はキューの順で保たれる。</summary>
    public sealed class FrameWriter : IDisposable
    {
        readonly BlockingCollection<byte[]> queue = new BlockingCollection<byte[]>(3);
        public readonly ConcurrentBag<byte[]> Pool = new ConcurrentBag<byte[]>();
        readonly Process process;
        readonly Thread thread;
        readonly StringBuilder log = new StringBuilder();
        volatile string failure;
        public int Written;

        public FrameWriter(string args)
        {
            process = FFmpeg.Start(FFmpeg.Exe, args, true, log);
            thread = new Thread(() =>
            {
                try
                {
                    var stream = process.StandardInput.BaseStream;
                    foreach (var frame in queue.GetConsumingEnumerable())
                    {
                        stream.Write(frame, 0, frame.Length);
                        Interlocked.Increment(ref Written);
                        Pool.Add(frame);
                    }
                    stream.Flush();
                    process.StandardInput.Close();
                }
                catch (Exception e) { failure = e.Message; }
            }) { IsBackground = true };
            thread.Start();
        }

        public string Log { get { lock (log) return log.ToString(); } }
        public string Failure => failure ?? (process.HasExited && process.ExitCode != 0 ? "FFmpeg が終了しました(" + process.ExitCode + ")" : null);
        /// <summary>キューが一杯なら false。次の更新でやり直す。</summary>
        public bool Ready => queue.Count < queue.BoundedCapacity;
        public void Add(byte[] frame) => queue.Add(frame);
        public void Complete() { if (!queue.IsAddingCompleted) queue.CompleteAdding(); }
        public bool Finished => !thread.IsAlive && process.HasExited;
        public int ExitCode => process.ExitCode;

        public void Dispose()
        {
            Complete();
            try { if (!process.HasExited) { if (!process.WaitForExit(200)) process.Kill(); process.WaitForExit(2000); } } catch { }
            thread.Join(2000);
            process.Dispose();
        }
    }
}

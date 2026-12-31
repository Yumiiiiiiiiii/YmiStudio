using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Ymi.PhotoStudio
{
    /// <summary>音声の読み込み、波形、簡易リップシンク、書き出し時の合成。外部APIは使わない。</summary>
    public static class VideoAudio
    {
        public const int Rate = 16000;
        static readonly Dictionary<string, float[]> cache = new Dictionary<string, float[]>();

        /// <summary>FFmpeg で 16kHz モノラルにして読む。読めなければ空。</summary>
        public static float[] Samples(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path) || !FFmpeg.Available) return Array.Empty<float>();
            var key = path + "|" + File.GetLastWriteTimeUtc(path).Ticks;
            if (cache.TryGetValue(key, out var found)) return found;
            // 同じファイルの古い内容は捨てる
            foreach (var old in cache.Keys.Where(k => k.StartsWith(path + "|")).ToList()) cache.Remove(old);
            var info = new ProcessStartInfo(FFmpeg.Exe, $"-v quiet -i {FFmpeg.Quote(path)} -f f32le -ac 1 -ar {Rate} -")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using (var p = Process.Start(info))
            using (var memory = new MemoryStream())
            {
                // 読み込みが止まっても画面を固め続けないように時間で打ち切る
                if (!p.StandardOutput.BaseStream.CopyToAsync(memory).Wait(60000)) { p.Kill(); return cache[key] = Array.Empty<float>(); }
                p.WaitForExit(5000);
                var bytes = memory.ToArray();
                var samples = new float[bytes.Length / 4];
                Buffer.BlockCopy(bytes, 0, samples, 0, samples.Length * 4);
                return cache[key] = samples;
            }
        }

        public static double Duration(AudioItem a)
        {
            var total = Samples(a.path).Length / (double)Rate;
            var rest = Math.Max(0, total - a.trim);
            return a.length > 0 ? (a.loop ? a.length : Math.Min(a.length, rest)) : rest;
        }

        /// <summary>タイムライン上の時刻に対応する音声内のサンプル位置。範囲外は -1。</summary>
        static int Index(AudioItem a, double seconds, float[] samples)
        {
            var local = seconds - a.start;
            // 長さ0のループは動画の最後まで繰り返す
            if (local < 0 || samples.Length == 0 || (!(a.loop && a.length <= 0) && local >= Duration(a))) return -1;
            var from = (int)(a.trim * Rate);
            var span = samples.Length - from;
            if (span <= 0) return -1;
            var i = (int)(local * Rate);
            // 2周目以降はファイルの先頭から(書き出し時の繰り返し方と合わせる)
            return a.loop ? (from + i) % samples.Length : from + Math.Min(i, span - 1);
        }

        static float Band(float[] x, int start, int count, float hz)
        {
            // Goertzel法: 1つの周波数の強さ
            double w = 2 * Math.PI * hz / Rate, c = 2 * Math.Cos(w), s1 = 0, s2 = 0;
            for (int i = 0; i < count; i++)
            {
                var s = x[start + i] + c * s1 - s2;
                s2 = s1; s1 = s;
            }
            return (float)Math.Sqrt(Math.Max(0, s1 * s1 + s2 * s2 - c * s1 * s2)) / count;
        }

        // 母音ごとの2つの山(Hz)。声の高さや声質でずれるので推定は目安
        static readonly (string slot, float f1, float f2)[] Vowels =
        {
            ("mouthA", 800, 1200), ("mouthI", 300, 2300), ("mouthU", 350, 1300), ("mouthE", 500, 1900), ("mouthO", 500, 850),
        };

        public static (string slot, float weight) Mouth(AudioItem a, double seconds)
        {
            var x = Samples(a.path);
            var at = Index(a, seconds, x);
            if (at < 0) return (null, 0);
            const int window = 640;          // 40ms
            var start = Math.Max(0, Math.Min(at - window / 2, x.Length - window));
            if (x.Length < window) return (null, 0);
            double sum = 0;
            for (int i = 0; i < window; i++) sum += x[start + i] * x[start + i];
            var weight = (float)Math.Min(1, Math.Sqrt(sum / window) * 6 * Math.Max(0, a.volume));
            if (weight < 0.08f) return (null, 0);
            var best = Vowels.OrderByDescending(v => Band(x, start, window, v.f1) + Band(x, start, window, v.f2) * 1.5f).First();
            return (best.slot, weight);
        }

        public static float[] Peaks(AudioItem a, int columns)
        {
            var x = Samples(a.path);
            var peaks = new float[Math.Max(1, columns)];
            var duration = Duration(a);
            for (int i = 0; i < peaks.Length; i++)
            {
                var from = Index(a, a.start + duration * i / peaks.Length, x);
                if (from < 0) continue;
                var count = Math.Max(1, (int)(duration * Rate / peaks.Length));
                for (int k = 0; k < count && from + k < x.Length; k += 8) peaks[i] = Math.Max(peaks[i], Math.Abs(x[from + k]));
            }
            return peaks;
        }

        /// <summary>区間を連結し、音声を全体で1回だけ合成する引数。</summary>
        public static string MuxArgs(VideoProject p, int firstFrame, int frames, string list, string output)
        {
            var N = CultureInfo.InvariantCulture;
            var from = p.Time(firstFrame);
            var length = p.Time(frames);
            var args = new StringBuilder($"-hide_banner -loglevel error -y -f concat -safe 0 -i {FFmpeg.Quote(list)}");
            var filters = new List<string>();
            var count = 0;
            foreach (var a in p.audio)
            {
                if (a.mute || !File.Exists(a.path)) continue;
                var begin = a.start - from;
                var duration = a.loop && a.length <= 0 && Duration(a) > 0 ? length - begin : Duration(a);
                var end = Math.Min(length, begin + duration);
                if (end <= 0 || begin >= length) continue;
                var skip = Math.Max(0, -begin);
                if (a.loop) args.Append(" -stream_loop -1");
                args.Append($" -i {FFmpeg.Quote(a.path)}");
                count++;
                var f = new List<string> { $"atrim=start={(a.trim + skip).ToString("0.######", N)}:duration={(end - Math.Max(0, begin)).ToString("0.######", N)}", "asetpts=PTS-STARTPTS" };
                if (a.fadeIn > 0 && skip <= 0) f.Add($"afade=t=in:d={a.fadeIn.ToString("0.###", N)}");
                if (a.fadeOut > 0) f.Add($"afade=t=out:st={Math.Max(0, end - Math.Max(0, begin) - a.fadeOut).ToString("0.###", N)}:d={a.fadeOut.ToString("0.###", N)}");
                f.Add($"volume={a.volume.ToString("0.###", N)}");
                f.Add("aformat=sample_rates=48000:channel_layouts=stereo");
                if (begin > 0) f.Add($"adelay={(int)Math.Round(begin * 1000)}:all=1");
                filters.Add($"[{count}:a]{string.Join(",", f)}[a{count}]");
            }
            if (count == 0) return args + $" -map 0:v -c copy {FFmpeg.Quote(output)}";
            var inputs = string.Concat(Enumerable.Range(1, count).Select(i => $"[a{i}]"));
            filters.Add($"{inputs}amix=inputs={count}:normalize=0:duration=longest,apad,atrim=duration={length.ToString("0.######", N)}[out]");
            var codec = p.output.format == "webm" ? "libopus" : "aac";
            args.Append($" -filter_complex \"{string.Join(";", filters)}\" -map 0:v -map \"[out]\" -c:v copy -c:a {codec} -b:a 192k {FFmpeg.Quote(output)}");
            return args.ToString();
        }
    }
}

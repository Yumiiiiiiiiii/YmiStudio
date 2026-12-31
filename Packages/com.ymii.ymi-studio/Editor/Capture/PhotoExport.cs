using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    [Serializable]
    public class ExportSettings
    {
        public int width = 2048;
        public int height = 2560;
        public string format = "png";        // png / jpg / exr
        public CaptureMode mode = CaptureMode.Full;
        public string folder = "";           // 空なら <Project>/YmiPhotos
        public string template = "{date}_{avatar}_{preset}_{n}";
        public int jpgQuality = 95;
    }

    /// <summary>ファイル名、連番、保存先、履歴。撮影そのものは StudioSession が行う。</summary>
    public static class PhotoExport
    {
        public static readonly (string name, int w, int h)[] Sizes =
        {
            ("縦 4:5 (2048×2560)", 2048, 2560), ("正方形 (2048×2048)", 2048, 2048), ("HD 1280×720", 1280, 720),
            ("フルHD 1920×1080", 1920, 1080), ("WQHD 2560×1440", 2560, 1440), ("4K 3840×2160", 3840, 2160),
            ("8K 7680×4320", 7680, 4320), ("スマホ 1080×1920", 1080, 1920), ("縦4K 2160×3840", 2160, 3840),
            ("SNS 4:5 (1080×1350)", 1080, 1350), ("アイコン 1024×1024", 1024, 1024), ("正方形 4096×4096", 4096, 4096),
        };

        public static string Folder(ExportSettings s) =>
            string.IsNullOrEmpty(s.folder) ? Path.Combine(UserStore.ProjectRoot, "YmiPhotos") : s.folder;

        static string Clean(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Trim().TrimEnd('.');
        }

        /// <summary>既存ファイルを上書きしないパスを返す。</summary>
        public static string NextPath(ExportSettings s, string avatar, string preset, DateTime now)
        {
            var template = string.IsNullOrWhiteSpace(s.template) ? "{date}_{n}" : s.template;
            if (!template.Contains("{n}")) template += "_{n}";
            var folder = Folder(s);
            for (int n = 1; ; n++)
            {
                var name = Clean(template
                    .Replace("{date}", now.ToString("yyyyMMdd"))
                    .Replace("{time}", now.ToString("HHmmss"))
                    .Replace("{avatar}", avatar)
                    .Replace("{preset}", preset)
                    .Replace("{size}", $"{s.width}x{s.height}")
                    .Replace("{n}", n.ToString("000")));
                var path = Path.Combine(folder, name + "." + s.format);
                if (!File.Exists(path)) return path;
            }
        }

        public static List<string> History(ExportSettings s, int limit = 60)
        {
            var folder = Folder(s);
            if (!Directory.Exists(folder)) return new List<string>();
            return new DirectoryInfo(folder).GetFiles()
                .Where(f => f.Extension == ".png" || f.Extension == ".jpg" || f.Extension == ".exr")
                .OrderByDescending(f => f.LastWriteTimeUtc).Take(limit).Select(f => f.FullName).ToList();
        }

        /// <summary>Windowsのクリップボードへ画像をコピーする(PowerShellを利用)。</summary>
        public static bool CopyToClipboard(string path)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor || !File.Exists(path)) return false;
            // パスはスクリプトに埋め込まず環境変数で渡す(ファイル名に記号があっても実行されない)
            const string script = "$ErrorActionPreference='Stop';Add-Type -AssemblyName System.Windows.Forms,System.Drawing;" +
                                  "$i=[Drawing.Image]::FromFile($env:YPS_PATH);[Windows.Forms.Clipboard]::SetImage($i);$i.Dispose()";
            var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
            try
            {
                var info = new ProcessStartInfo("powershell.exe", "-NoProfile -STA -EncodedCommand " + encoded)
                    { UseShellExecute = false, CreateNoWindow = true };
                info.EnvironmentVariables["YPS_PATH"] = Path.GetFullPath(path);
                using (var p = Process.Start(info))
                {
                    if (p == null) return false;
                    if (p.WaitForExit(15000)) return p.ExitCode == 0;
                    p.Kill();
                    return false;
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[Ymi Photo Studio] クリップボードにコピーできませんでした: " + e.Message);
                return false;
            }
        }
    }
}

using System;
using System.IO;
using UnityEngine;

namespace Ymi.PhotoStudio.Mmd
{
    /// <summary>
    /// モデルのテクスチャ(PNG/JPG/BMP/TGA)。中身で形式を判定し、色の変換をしないテクスチャ(linear)として読む。
    /// MMD はガンマ空間のまま陰影と合成を行うため。
    /// </summary>
    public static class MmdImage
    {
        public const int MaxSize = 8192;
        const long MaxBytes = 128L << 20;

        /// <summary>モデルのフォルダ内の相対パスだけを許す。外へ出る指定・絶対パス・リンクは null。</summary>
        public static string Resolve(string folder, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || relative.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
            var rel = relative.Replace('\\', '/');
            if (rel.StartsWith("/") || rel.IndexOf(':') >= 0) return null;
            foreach (var part in rel.Split('/'))
                if (part == "..") return null;
            var root = Path.GetFullPath(folder).Replace('\\', '/').TrimEnd('/');
            var full = Path.GetFullPath(root + "/" + rel).Replace('\\', '/');
            if (!full.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) return null;
            for (var p = full; p != null && p.Length > root.Length; p = Path.GetDirectoryName(p)?.Replace('\\', '/'))
                if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) return null;
            return full;
        }

        public static Texture2D Load(string path)
        {
            if (new FileInfo(path).Length > MaxBytes) throw new InvalidDataException("画像が大きすぎます。");
            return Decode(File.ReadAllBytes(path));
        }

        public static Texture2D Decode(byte[] d)
        {
            if (d.Length < 18) throw new InvalidDataException("画像が短すぎます。");
            var png = d[0] == 0x89 && d[1] == 'P' && d[2] == 'N' && d[3] == 'G';
            var jpg = d[0] == 0xFF && d[1] == 0xD8;
            if (png || jpg)
            {
                if (png) Check(BigEndian(d, 16), BigEndian(d, 20)); else CheckJpeg(d);
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, true);
                if (ImageConversion.LoadImage(texture, d)) return texture;
                UnityEngine.Object.DestroyImmediate(texture);
                throw new InvalidDataException("画像を読めません。");
            }
            try { return d[0] == 'B' && d[1] == 'M' ? Bmp(d) : Tga(d); }
            catch (IndexOutOfRangeException) { throw new InvalidDataException("画像が途中で切れています。"); }
            catch (ArgumentException) { throw new InvalidDataException("画像が壊れています。"); }
        }

        static long BigEndian(byte[] d, int at) => d.Length < at + 4 ? 0 : ((long)d[at] << 24) | ((long)d[at + 1] << 16) | ((long)d[at + 2] << 8) | d[at + 3];

        static void Check(long width, long height)
        {
            if (width < 1 || height < 1 || width > MaxSize || height > MaxSize) throw new InvalidDataException("画像の大きさが不正です。");
        }

        static void CheckJpeg(byte[] d)
        {
            var at = 2;
            while (at + 9 < d.Length)
            {
                if (d[at] != 0xFF) { at++; continue; }
                var marker = d[at + 1];
                if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC)
                {
                    Check((d[at + 7] << 8) | d[at + 8], (d[at + 5] << 8) | d[at + 6]);
                    return;
                }
                if (marker == 0xFF || marker >= 0xD0 && marker <= 0xD9 || marker == 0x01) { at++; continue; }
                at += 2 + ((d[at + 2] << 8) | d[at + 3]);
            }
            throw new InvalidDataException("JPEGの大きさが分かりません。");
        }

        static Texture2D Make(int width, int height, Color32[] pixels)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true, true);
            texture.SetPixels32(pixels);
            texture.Apply(true);
            return texture;
        }

        static Texture2D Bmp(byte[] d)
        {
            var offset = BitConverter.ToInt32(d, 10);
            var header = BitConverter.ToInt32(d, 14);
            var width = BitConverter.ToInt32(d, 18);
            var signed = (long)BitConverter.ToInt32(d, 22);
            var bits = BitConverter.ToUInt16(d, 28);
            var compression = BitConverter.ToInt32(d, 30);
            Check(width, Math.Abs(signed));
            var height = (int)Math.Abs(signed);
            if (bits != 8 && bits != 24 && bits != 32 || compression != 0 && !(compression == 3 && bits == 32))
                throw new InvalidDataException("未対応のBMPです。");
            var stride = (width * bits + 31) / 32 * 4;
            if (offset < 0 || offset + (long)stride * height > d.Length) throw new InvalidDataException("BMPが途中で切れています。");
            var palette = 14 + header;
            var pixels = new Color32[width * height];
            var anyAlpha = false;
            for (int y = 0; y < height; y++)
            {
                // Unity は下の行から並ぶ。高さが負の BMP は上の行から
                var row = offset + stride * (signed > 0 ? y : height - 1 - y);
                for (int x = 0; x < width; x++)
                {
                    var at = bits == 8 ? palette + d[row + x] * 4 : row + x * (bits / 8);
                    var a = bits == 32 ? d[at + 3] : (byte)255;
                    anyAlpha |= bits == 32 && a != 0;
                    pixels[y * width + x] = new Color32(d[at + 2], d[at + 1], d[at], a);
                }
            }
            // 32bit でもアルファを使っていない(すべて0の)ファイルは不透明として扱う
            if (bits == 32 && !anyAlpha)
                for (int i = 0; i < pixels.Length; i++) pixels[i].a = 255;
            return Make(width, height, pixels);
        }

        static Texture2D Tga(byte[] d)
        {
            int type = d[2], width = d[12] | d[13] << 8, height = d[14] | d[15] << 8, bits = d[16];
            if (d[1] != 0 || type != 2 && type != 3 && type != 10 && type != 11 || bits != 8 && bits != 24 && bits != 32)
                throw new InvalidDataException("対応していない画像形式です。");
            Check(width, height);
            var at = 18 + d[0];
            var size = bits / 8;
            var topDown = (d[17] & 0x20) != 0;
            var rightToLeft = (d[17] & 0x10) != 0;
            var pixels = new Color32[width * height];
            var total = pixels.Length;
            Color32 Read()
            {
                var c = size == 1 ? new Color32(d[at], d[at], d[at], 255)
                    : new Color32(d[at + 2], d[at + 1], d[at], size == 4 ? d[at + 3] : (byte)255);
                at += size;
                return c;
            }
            void Put(int i, Color32 c)
            {
                int x = i % width, y = i / width;
                pixels[(topDown ? height - 1 - y : y) * width + (rightToLeft ? width - 1 - x : x)] = c;
            }
            if (type < 8)
                for (int i = 0; i < total; i++) Put(i, Read());
            else
                for (int i = 0; i < total;)
                {
                    int packet = d[at++], count = (packet & 0x7F) + 1;
                    if (count > total - i) throw new InvalidDataException("TGAが壊れています。");
                    if ((packet & 0x80) != 0)
                    {
                        var c = Read();
                        for (int k = 0; k < count; k++) Put(i++, c);
                    }
                    else
                        for (int k = 0; k < count; k++) Put(i++, Read());
                }
            return Make(width, height, pixels);
        }
    }
}

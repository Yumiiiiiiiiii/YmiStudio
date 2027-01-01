using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio.Mcp
{
    public enum Access { Read, Capture, Edit }

    /// <summary>利用者に理由が分かる失敗。code はクライアントが分岐に使う。</summary>
    public sealed class ToolError : Exception
    {
        public readonly string Code;
        public ToolError(string code, string message) : base(message) { Code = code; }
    }

    public sealed class Param
    {
        public string name, type = "string", description;
        public bool required;
        public string[] options;
        public double? min, max;
    }

    public sealed class ToolResult
    {
        public JObject data = new JObject();
        public byte[] image;             // PNG または JPEG
        public string mime = "image/png";
        public static ToolResult Of(object anonymous) => new ToolResult { data = JObject.FromObject(anonymous) };
    }

    public sealed class Tool
    {
        public string name, description;
        public Access access;
        public bool destructive;
        public Param[] parameters;
        public Func<Args, ToolResult> run;

        public JObject Describe()
        {
            var properties = new JObject();
            foreach (var p in parameters)
            {
                var s = new JObject { ["type"] = p.type, ["description"] = p.description };
                if (p.options != null) s["enum"] = new JArray(p.options);
                if (p.min.HasValue) s["minimum"] = p.min;
                if (p.max.HasValue) s["maximum"] = p.max;
                if (p.type == "strings") { s["type"] = "array"; s["items"] = new JObject { ["type"] = "string" }; s["minItems"] = 1; s["maxItems"] = 32; }
                if (p.type == "array") { s["items"] = new JObject { ["type"] = "number" }; s["minItems"] = 3; s["maxItems"] = 3; }
                properties[p.name] = s;
            }
            return new JObject
            {
                ["name"] = name,
                ["description"] = description,
                ["inputSchema"] = new JObject
                {
                    ["type"] = "object", ["properties"] = properties,
                    ["required"] = new JArray(parameters.Where(p => p.required).Select(p => p.name)), ["additionalProperties"] = false,
                },
                ["annotations"] = new JObject
                {
                    ["readOnlyHint"] = access == Access.Read, ["destructiveHint"] = destructive,
                    ["idempotentHint"] = access == Access.Read, ["openWorldHint"] = false,
                },
            };
        }

        /// <summary>型・範囲・必須・未知の項目を確かめる。</summary>
        public void Validate(JObject args)
        {
            foreach (var property in args.Properties())
                if (parameters.All(p => p.name != property.Name)) throw new ToolError("invalid_argument", $"未知の引数です: {property.Name}");
            foreach (var p in parameters)
            {
                var v = args[p.name];
                if (v == null || v.Type == JTokenType.Null)
                {
                    if (p.required) throw new ToolError("invalid_argument", $"引数 {p.name} が必要です。");
                    continue;
                }
                var ok = p.type == "string" ? v.Type == JTokenType.String
                    : p.type == "boolean" ? v.Type == JTokenType.Boolean
                    : p.type == "integer" ? v.Type == JTokenType.Integer
                    : p.type == "number" ? v.Type == JTokenType.Integer || v.Type == JTokenType.Float
                    : p.type == "strings" ? v is JArray list && list.Count >= 1 && list.Count <= 32 && list.All(x => x.Type == JTokenType.String && ((string)x).Length <= 128)
                    : p.type == "array" ? v is JArray a && a.Count == 3 && a.All(x => (x.Type == JTokenType.Integer || x.Type == JTokenType.Float) && Finite((double)x))
                    : v.Type == JTokenType.Object;
                if (!ok) throw new ToolError("invalid_argument", $"引数 {p.name} の型が違います({p.type} が必要)。");
                if (p.options != null && !p.options.Contains((string)v))
                    throw new ToolError("invalid_argument", $"引数 {p.name} は {string.Join(" / ", p.options)} のいずれかです。");
                if (p.type == "number" || p.type == "integer")
                {
                    var n = (double)v;
                    if (!Finite(n) || p.min.HasValue && n < p.min || p.max.HasValue && n > p.max)
                        throw new ToolError("out_of_range", $"引数 {p.name} は {p.min}〜{p.max} の範囲です。");
                }
                if (p.type == "string" && ((string)v).Length > 2048) throw new ToolError("invalid_argument", $"引数 {p.name} が長すぎます。");
            }
        }

        static bool Finite(double d) => !double.IsNaN(d) && !double.IsInfinity(d);
    }

    public sealed class Args
    {
        public readonly JObject json;
        public Args(JObject json) => this.json = json;
        public bool Has(string name) => json[name] != null && json[name].Type != JTokenType.Null;
        public string Str(string name, string fallback = null) => Has(name) ? (string)json[name] : fallback;
        public float Num(string name, float fallback = 0) => Has(name) ? (float)json[name] : fallback;
        public int Int(string name, int fallback = 0) => Has(name) ? (int)json[name] : fallback;
        public bool Flag(string name, bool fallback = false) => Has(name) ? (bool)json[name] : fallback;
        public Vector3 Vec(string name, Vector3 fallback = default) =>
            Has(name) ? new Vector3((float)json[name][0], (float)json[name][1], (float)json[name][2]) : fallback;
    }

    /// <summary>読み書きしてよい場所。ここ以外のパスは、ツールの引数でもプロジェクトファイル内でも使わない。</summary>
    public static class PathGuard
    {
        public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath).Replace('\\', '/');
        public static string DataRoot => ProjectRoot + "/YmiPhotoStudioData";

        /// <summary>利用者がMCP設定画面で許可した、読み込み専用のフォルダ。</summary>
        public static List<string> ImportFolders
        {
            get => EditorPrefs.GetString(McpServer.PrefKey("imports"), "").Split('\n').Where(s => s.Length > 0).ToList();
            set => EditorPrefs.SetString(McpServer.PrefKey("imports"), string.Join("\n", value));
        }

        public static IEnumerable<string> ReadRoots => new[] { DataRoot, ProjectRoot + "/YmiPhotos", ProjectRoot + "/Assets" }.Concat(ImportFolders);

        public static string Read(string path)
        {
            var full = Full(path);
            if (!ReadRoots.Any(r => Inside(full, r)))
                throw new ToolError("path_not_allowed", "許可されていない場所です。YmiPhotoStudioData か Assets に置くか、Tools > Ymi Studio > MCP Settings で読み込みフォルダを追加してください。");
            NoLinks(full);
            if (!File.Exists(full)) throw new ToolError("file_not_found", "ファイルがありません: " + Path.GetFileName(full));
            return full;
        }

        static string Full(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || path.StartsWith(@"\\") || path.StartsWith("//"))
                throw new ToolError("path_not_allowed", "使えないパスです。");
            var full = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(DataRoot, path)).Replace('\\', '/');
            if (full.StartsWith("//") || full.IndexOf(':', 2) >= 0) throw new ToolError("path_not_allowed", "使えないパスです。");
            return full;
        }

        static bool Inside(string full, string root) =>
            full.StartsWith(Path.GetFullPath(root).Replace('\\', '/').TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);

        /// <summary>途中にシンボリックリンクやジャンクションがあれば拒否する(許可フォルダの外へ抜けられるため)。</summary>
        static void NoLinks(string full)
        {
            for (var p = full; !string.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
            {
                if (ReadRoots.Any(r => string.Equals(Path.GetFullPath(r).Replace('\\', '/').TrimEnd('/'), p.Replace('\\', '/').TrimEnd('/'), StringComparison.OrdinalIgnoreCase))) return;
                if ((File.Exists(p) || Directory.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                    throw new ToolError("path_not_allowed", "リンクを含むパスは使えません。");
            }
        }

        /// <summary>保存先のファイル名。フォルダの指定は受け付けない。</summary>
        public static string Name(string name, string fallback)
        {
            if (string.IsNullOrEmpty(name)) return fallback;
            if (name.Length > 80 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains("..") || name.EndsWith(".") || name.EndsWith(" "))
                throw new ToolError("path_not_allowed", "ファイル名だけを指定してください(フォルダや記号は使えません)。");
            return name;
        }

        /// <summary>保存データの中に埋め込まれたパスを確かめる。</summary>
        public static void CheckEmbedded(JToken token)
        {
            var keys = new HashSet<string> { "imagePath", "path", "clipPath", "facePath", "lipPath", "sourceModel", "mmdLight", "folder", "id" };
            foreach (var property in ((JContainer)token).Descendants().OfType<JProperty>().Where(p => keys.Contains(p.Name) && p.Value.Type == JTokenType.String))
            {
                var value = (string)property.Value;
                if (string.IsNullOrEmpty(value) || !Path.IsPathRooted(value) && !value.Contains("..")) continue;
                var full = Full(value);
                if (property.Name == "folder" ? !Inside(full + "/x", DataRoot) : !ReadRoots.Any(r => Inside(full, r)))
                    throw new ToolError("path_not_allowed", $"ファイルが許可されていない場所を参照しています({property.Name})。");
            }
        }
    }
}

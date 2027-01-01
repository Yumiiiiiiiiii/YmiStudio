using System;
using System.Collections.Generic;
using System.Linq;

namespace Ymi.PhotoStudio.Mcp
{
    /// <summary>
    /// 別のパッケージが MCP ツールを足すための窓口。呼ぶ側は [InitializeOnLoad] で登録する。
    /// 登録はメモリ上だけなので、再コンパイルやパッケージの削除(どちらもドメインの再読み込み)で消え、残っている物が登録し直す。
    /// ドメインを再読み込みしない Play Mode では、そのまま残る。
    /// </summary>
    public static class McpExtensions
    {
        /// <summary>互換性が壊れる変更をしたら上げる。</summary>
        public const int ApiVersion = 1;

        static readonly Dictionary<string, List<Tool>> owners = new Dictionary<string, List<Tool>>();

        public static IEnumerable<Tool> Tools => owners.OrderBy(p => p.Key, StringComparer.Ordinal).SelectMany(p => p.Value);

        public static IEnumerable<string> Owners => owners.Keys;

        /// <summary>
        /// owner(パッケージ名)のツールを登録する。同じ owner の登録は置き換える。
        /// 版が違う、名前が空、標準や他の owner と同じ名前がある場合は、何も登録せず false を返す。
        /// </summary>
        public static bool Register(string owner, int apiVersion, IEnumerable<Tool> tools, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(owner)) { error = "owner が空です。"; return false; }
            if (apiVersion != ApiVersion) { error = $"拡張APIの版が違います(Studio: {ApiVersion}, 拡張: {apiVersion})。"; return false; }
            var list = tools?.ToList() ?? new List<Tool>();
            var taken = new HashSet<string>(McpTools.All.Concat(owners.Where(p => p.Key != owner).SelectMany(p => p.Value)).Select(t => t.name));
            taken.Add("studio_lock");
            taken.Add("studio_unlock");
            foreach (var tool in list)
            {
                if (tool == null || string.IsNullOrWhiteSpace(tool.name) || tool.run == null || tool.parameters == null) { error = "ツールの定義が不完全です。"; return false; }
                if (!taken.Add(tool.name)) { error = "同じ名前のツールがあります: " + tool.name; return false; }
            }
            owners[owner] = list;
            return true;
        }

        public static bool Unregister(string owner) => owner != null && owners.Remove(owner);
    }
}

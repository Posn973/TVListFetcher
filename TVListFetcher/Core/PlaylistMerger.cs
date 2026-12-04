using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace TVListFetcher.Core
{
    /// <summary>プレイリストの1チャンネル分（#EXTINF などの行と URL）。</summary>
    public sealed class M3uItem
    {
        public List<string> InfoLines { get; } = new();
        public string Url { get; init; } = "";

        /// <summary>#EXTVLCOPT:http-referrer= の値（生存確認でも同じものを送る）。</summary>
        public string? Referrer => Option("http-referrer");
        public string? UserAgent => Option("http-user-agent");

        private string? Option(string name)
        {
            var prefix = "#EXTVLCOPT:" + name + "=";
            var line = InfoLines.FirstOrDefault(l => l.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            return line?.Substring(prefix.Length).Trim();
        }
    }

    /// <summary>複数サイトのプレイリストを1本にまとめる。</summary>
    public static class PlaylistMerger
    {
        public static List<M3uItem> Parse(string text)
        {
            var items = new List<M3uItem>();
            var pending = new List<string>();
            foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                var line = raw.Trim().TrimStart('﻿');
                if (line.Length == 0) continue;
                if (line.StartsWith("#EXTM3U", StringComparison.OrdinalIgnoreCase)) continue; // 先頭の見出し行は作り直す
                if (line.StartsWith('#'))
                {
                    pending.Add(line);
                    continue;
                }
                var item = new M3uItem { Url = line };
                item.InfoLines.AddRange(pending);
                pending.Clear();
                items.Add(item);
            }
            return items;
        }

        /// <summary>優先順に並んだリストを合わせる。同じ URL は先に出てきたほうだけ残す。</summary>
        public static List<M3uItem> Merge(IEnumerable<List<M3uItem>> listsInPriorityOrder)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<M3uItem>();
            foreach (var list in listsInPriorityOrder)
                foreach (var item in list)
                    if (seen.Add(NormalizeUrl(item.Url))) result.Add(item);
            return result;
        }

        private static string NormalizeUrl(string url)
        {
            url = url.Trim();
            // ホスト名は大文字小文字を区別しないが、パス・クエリ・末尾の / は区別する。
            return Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.AbsoluteUri : url;
        }

        /// <summary>つながらなかったチャンネルを末尾に回す（それぞれの中の順番は変えない）。</summary>
        public static List<M3uItem> DeadToEnd(List<M3uItem> items, ISet<string> deadUrls) =>
            items.Where(i => !deadUrls.Contains(i.Url)).Concat(items.Where(i => deadUrls.Contains(i.Url))).ToList();

        public static string Build(IEnumerable<M3uItem> items)
        {
            var sb = new StringBuilder("#EXTM3U\n");
            foreach (var i in items)
            {
                foreach (var l in i.InfoLines) sb.Append(l).Append('\n');
                sb.Append(i.Url).Append('\n');
            }
            return sb.ToString();
        }
    }
}

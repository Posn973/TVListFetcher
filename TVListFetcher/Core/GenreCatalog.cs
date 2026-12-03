using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace TVListFetcher.Core
{
    /// <summary>ジャンル1つ分の定義。</summary>
    public sealed class Genre
    {
        public string Id { get; init; } = "";          // music など（キーに使う）
        public string TitleJa { get; init; } = "";     // 画面に出す名前（日本語）
        public string TitleEn { get; init; } = "";     // 画面に出す名前（英語）
        public string Title => Lang.T(TitleJa, TitleEn);
        public string Icon { get; init; } = "";        // 名前の前に付ける記号
        public string[] FreeTvNames { get; init; } = Array.Empty<string>();   // Free-TV の zz_ ファイル
        public string[] NexonicCategories { get; init; } = Array.Empty<string>();
        public string[] IptvOrgCategories { get; init; } = Array.Empty<string>();

        public string Label => $"{Icon} {Title}";
    }

    /// <summary>
    /// ジャンル（音楽・ニュースなど）：3サイトのジャンル別プレイリスト（全世界）を集めて、国ごとに分ける。
    ///   キー：g_ + ジャンル + _ + 国コード（例 g_music_jp）。国が分からないものは国コード unknown（国不明）。
    /// </summary>
    public static class GenreCatalog
    {
        public const string KeyPrefix = "g_";
        public const string UnknownCode = "unknown";

        public static readonly Genre[] All =
        {
            new() { Id = "music",   TitleJa = "音楽", TitleEn = "Music", Icon = "♪", FreeTvNames = new[] { "zz_music_en" },
                    NexonicCategories = new[] { "music" },  IptvOrgCategories = new[] { "music" } },
            new() { Id = "news",    TitleJa = "ニュース", TitleEn = "News", Icon = "◆", FreeTvNames = new[] { "zz_news_en", "zz_news_ar", "zz_news_es" },
                    NexonicCategories = new[] { "news" },   IptvOrgCategories = new[] { "news" } },
            new() { Id = "sports",  TitleJa = "スポーツ", TitleEn = "Sports", Icon = "●",
                    NexonicCategories = new[] { "sports" }, IptvOrgCategories = new[] { "sports" } },
            new() { Id = "anime",   TitleJa = "アニメ・キッズ", TitleEn = "Anime & Kids", Icon = "★",
                    NexonicCategories = new[] { "kids" },   IptvOrgCategories = new[] { "animation", "kids" } },
            new() { Id = "movies",  TitleJa = "映画", TitleEn = "Movies", Icon = "▶", FreeTvNames = new[] { "zz_movies" },
                    NexonicCategories = new[] { "movies" }, IptvOrgCategories = new[] { "movies" } },
            new() { Id = "weather", TitleJa = "天気", TitleEn = "Weather", Icon = "☀",
                    NexonicCategories = new[] { "weather" }, IptvOrgCategories = new[] { "weather" } },
        };

        public static Genre? Find(string id) => All.FirstOrDefault(g => g.Id == id);

        /// <summary>ジャンルのほうに移した Free-TV の zz_ ファイル（国別の一覧には出さない）。</summary>
        public static readonly HashSet<string> FreeTvNamesInGenres =
            new(All.SelectMany(g => g.FreeTvNames));

        // ---- キー ----
        public static bool IsGenreKey(string key) => key.StartsWith(KeyPrefix, StringComparison.Ordinal);
        public static string KeyFor(Genre g, string code) => KeyPrefix + g.Id + "_" + code;

        /// <summary>g_music_jp → (music, jp)。</summary>
        public static (Genre Genre, string Code)? ParseKey(string key)
        {
            if (!IsGenreKey(key)) return null;
            var rest = key.Substring(KeyPrefix.Length);
            var cut = rest.IndexOf('_');
            if (cut <= 0) return null;
            var g = Find(rest.Substring(0, cut));
            return g == null ? null : (g, rest.Substring(cut + 1));
        }

        /// <summary>以前の版の音楽キー（m_jp）を新しいキー（g_music_jp）にする。</summary>
        public static string? MigrateOldMusicKey(string key) =>
            key.StartsWith("m_", StringComparison.Ordinal) ? KeyPrefix + "music_" + key.Substring(2) : null;

        // ---- URL ----
        public static List<(SourceId Source, string Url)> Urls(Genre g, Func<SourceId, bool> enabled)
        {
            var list = new List<(SourceId, string)>();
            if (enabled(SourceId.FreeTv))
                foreach (var n in g.FreeTvNames) list.Add((SourceId.FreeTv, Sources.FreeTvUrl(n)));
            if (enabled(SourceId.Nexonic))
                foreach (var c in g.NexonicCategories)
                    list.Add((SourceId.Nexonic, "https://nexonic-technologies.github.io/nexonic-iptv/playlists/categories/" + c + ".m3u"));
            if (enabled(SourceId.IptvOrg))
                foreach (var c in g.IptvOrgCategories)
                    list.Add((SourceId.IptvOrg, "https://iptv-org.github.io/iptv/categories/" + c + ".m3u"));
            return list;
        }

        // ---- 国の判定 ----
        private static readonly Regex CountryAttr = new(@"tvg-country=""([^""]*)""", RegexOptions.IgnoreCase);
        private static readonly Regex TvgIdAttr = new(@"tvg-id=""([^""]*)""", RegexOptions.IgnoreCase);
        private static readonly Regex IdCountry = new(@"\.([a-z]{2})(?:@|$)", RegexOptions.IgnoreCase);

        /// <summary>チャンネルの国コード（tvg-country、無ければ tvg-id の末尾 .jp など）。分からなければ unknown。</summary>
        public static string CountryOf(M3uItem item)
        {
            var info = item.InfoLines.FirstOrDefault(l => l.StartsWith("#EXTINF", StringComparison.OrdinalIgnoreCase)) ?? "";
            var m = CountryAttr.Match(info);
            if (m.Success)
            {
                var first = m.Groups[1].Value.Split(';', ',')[0].Trim().ToLowerInvariant();
                if (first.Length == 2) return Normalize(first);
            }
            var id = TvgIdAttr.Match(info);
            if (id.Success)
            {
                var c = IdCountry.Match(id.Groups[1].Value);
                if (c.Success) return Normalize(c.Groups[1].Value.ToLowerInvariant());
            }
            return UnknownCode;
        }

        private static string Normalize(string code) => code == "gb" ? "uk" : code;

        public static string CountryName(string code) =>
            code == UnknownCode ? Lang.T("国不明", "Unknown country")
            : IsoCountries.TryGet(code, out var name, out _) ? name
            : code.ToUpperInvariant();

        /// <summary>国ごとに分ける（国コード → チャンネル）。</summary>
        public static Dictionary<string, List<M3uItem>> GroupByCountry(IEnumerable<M3uItem> items) =>
            items.GroupBy(CountryOf).ToDictionary(g => g.Key, g => g.ToList());

        /// <summary>
        /// 一覧に出す国（表示「日本（12）」）。読みを付けるので、国別と同じく あ行・か行… に分けられる。
        /// 国不明と、日本語名の無い国は「その他」の行に入る。
        /// </summary>
        public static List<CountryEntry> Entries(Genre g, Dictionary<string, List<M3uItem>> byCountry) =>
            byCountry.Select(kv =>
            {
                var known = IsoCountries.TryGet(kv.Key, out _, out var sortKey);
                return new CountryEntry
                {
                    Key = KeyFor(g, kv.Key),
                    Display = Lang.T($"{CountryName(kv.Key)}（{kv.Value.Count}）", $"{CountryName(kv.Key)} ({kv.Value.Count})"),
                    SortGroup = known ? 0 : (kv.Key == UnknownCode ? 2 : 1),
                    SortKey = known ? sortKey : kv.Key,
                };
            }).ToList();

        /// <summary>3サイトから取得してまとめる（同じ URL は1つ）。取れなかったサイト名も返す。</summary>
        public static async Task<(List<M3uItem> Items, List<string> Failed)> FetchAsync(
            HttpClient http, Genre g, Func<SourceId, bool> enabled, CancellationToken ct = default)
        {
            var urls = Urls(g, enabled);
            if (urls.Count == 0) throw new InvalidOperationException(Lang.T("オンにしているサイトには、このジャンルがありません", "None of the enabled sites has this genre."));
            var results = await Task.WhenAll(urls.Select(async u =>
            {
                try
                {
                    var text = (await http.GetStringAsync(u.Url, ct).ConfigureAwait(false)).TrimStart('﻿');
                    return text.StartsWith("#EXTM3U", StringComparison.Ordinal)
                        ? (u.Source, Items: (List<M3uItem>?)PlaylistMerger.Parse(text))
                        : (u.Source, Items: (List<M3uItem>?)null);
                }
                catch (Exception)
                {
                    return (u.Source, Items: (List<M3uItem>?)null);
                }
            })).ConfigureAwait(false);

            var failed = results.Where(r => r.Items == null).Select(r => Sources.DisplayName(r.Source)).Distinct().ToList();
            var ok = results.Where(r => r.Items != null).Select(r => r.Items!).ToList();
            if (ok.Count == 0) throw new InvalidDataException(Lang.T("どのサイトからも取得できませんでした", "Could not get it from any site."));
            return (PlaylistMerger.Merge(ok), failed);
        }

        // ---- 取れないとき用に、最後に取得した全体をジャンルごとに保存しておく ----
        private static string CachePath(string filesDir, Genre g) => Path.Combine(filesDir, "genre_" + g.Id + ".m3u");

        public static void SaveCache(string filesDir, Genre g, List<M3uItem> items)
        {
            var path = CachePath(filesDir, g);
            var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp"; // 同時に保存してもぶつからないよう毎回別の名前
            File.WriteAllText(tmp, PlaylistMerger.Build(items), new UTF8Encoding(false));
            File.Move(tmp, path, true);
        }

        public static List<M3uItem>? LoadCache(string filesDir, Genre g)
        {
            var path = CachePath(filesDir, g);
            return File.Exists(path) ? PlaylistMerger.Parse(File.ReadAllText(path, Encoding.UTF8)) : null;
        }
    }
}

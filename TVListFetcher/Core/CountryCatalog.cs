using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace TVListFetcher.Core
{
    /// <summary>
    /// Free-TV/IPTV の playlists フォルダーにある国別プレイリストの一覧を扱う。
    /// 一覧は GitHub API から取得し、端末に保存しておく（取れないときは保存分か内蔵の一覧を使う）。
    /// </summary>
    public static class CountryCatalog
    {
        public const string ListApiUrl = "https://api.github.com/repos/Free-TV/IPTV/contents/playlists";
        public const string RawBaseUrl = "https://raw.githubusercontent.com/Free-TV/IPTV/master/playlists/";

        private static readonly Regex FileNamePattern = new(@"^playlist_([a-z0-9_]+)\.m3u8$", RegexOptions.CultureInvariant);
        private static readonly Regex KeyPattern = new(@"^[a-z0-9_]+$", RegexOptions.CultureInvariant);

        public static bool IsValidKey(string key) => !string.IsNullOrEmpty(key) && KeyPattern.IsMatch(key);

        public static string RawUrl(string key) => RawBaseUrl + "playlist_" + key + ".m3u8";

        /// <summary>GitHub API の返答（JSON配列）から国のキー一覧を取り出す。</summary>
        public static List<string> ParseListJson(string json)
        {
            var keys = new List<string>();
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return keys;
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (!item.TryGetProperty("name", out var nameEl)) continue;
                if (item.TryGetProperty("type", out var typeEl) && typeEl.GetString() != "file") continue;
                var m = FileNamePattern.Match(nameEl.GetString() ?? "");
                if (m.Success) keys.Add(m.Groups[1].Value);
            }
            return keys.Distinct().ToList();
        }

        public static async Task<List<string>> FetchKeysAsync(HttpClient http, CancellationToken ct = default)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, ListApiUrl);
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var res = await http.SendAsync(req, ct).ConfigureAwait(false);
            res.EnsureSuccessStatusCode();
            var json = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var keys = ParseListJson(json);
            if (keys.Count == 0) throw new InvalidDataException(Lang.T("一覧が空でした", "The list was empty."));
            return keys;
        }

        public static List<string>? LoadCached(string filesDir)
        {
            var path = CachePath(filesDir);
            if (!File.Exists(path)) return null;
            var keys = File.ReadAllLines(path, Encoding.UTF8).Select(s => s.Trim()).Where(IsValidKey).Distinct().ToList();
            return keys.Count > 0 ? keys : null;
        }

        public static void SaveCache(string filesDir, IEnumerable<string> keys)
        {
            Directory.CreateDirectory(filesDir);
            var path = CachePath(filesDir);
            var tmp = path + ".tmp";
            File.WriteAllLines(tmp, keys.Where(IsValidKey), Encoding.UTF8);
            File.Move(tmp, path, true);
        }

        private static string CachePath(string filesDir) => Path.Combine(filesDir, "countries.txt");

        /// <summary>初回起動でネットにつながらない時のための内蔵一覧（2026年12月時点）。</summary>
        public static readonly string[] BuiltInKeys =
        {
            "albania","andorra","argentina","armenia","australia","austria","azerbaijan","belarus","belgium",
            "bosnia_and_herzegovina","brazil","bulgaria","canada","chad","chile","china","costa_rica","croatia",
            "cyprus","czech_republic","denmark","dominican_republic","egypt","estonia","faroe_islands","finland",
            "france","georgia","germany","greece","greenland","hong_kong","hongkong","hungary","iceland","india",
            "indonesia","iran","iraq","ireland","israel","italy","japan","kazakhstan","kenya","korea","kosovo",
            "latvia","lebanon","lithuania","luxembourg","macau","malta","mexico","moldova","monaco","mongolia",
            "montenegro","netherlands","nigeria","north_korea","north_macedonia","norway","paraguay","peru",
            "poland","portugal","qatar","romania","russia","san_marino","saudi_arabia","serbia","slovakia",
            "slovenia","somalia","spain","spain_vod","sweden","switzerland","taiwan","trinidad","turkey",
            "turkmenistan","uk","ukraine","united_arab_emirates","usa","usa_vod","venezuela",
            "zz_documentaries_ar","zz_documentaries_en","zz_movies","zz_music_en","zz_news_ar","zz_news_en",
            "zz_news_es","zz_vod_it",
        };
    }
}

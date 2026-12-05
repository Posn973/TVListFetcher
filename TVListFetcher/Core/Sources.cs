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
    /// <summary>取得するサイト。値の小さい順に、合わせるときの優先順（重複したら先のほうを残す）。</summary>
    public enum SourceId
    {
        FreeTv = 0,   // Free-TV/IPTV（日本語のチャンネル名が多い）
        Nexonic = 1,  // Nexonic IPTV（配信・自動確認つき）
        IptvOrg = 2,  // iptv-org（件数が最も多い・毎日更新）
        GitHubTopics = 3,
    }

    /// <summary>サイトごとの URL と、国の一覧の取り出し方。</summary>
    public static class Sources
    {
        public static readonly SourceId[] All = { SourceId.FreeTv, SourceId.Nexonic, SourceId.IptvOrg, SourceId.GitHubTopics };

        public static string DisplayName(SourceId s) => s switch
        {
            SourceId.FreeTv => "Free-TV",
            SourceId.Nexonic => "Nexonic",
            SourceId.IptvOrg => "iptv-org",
            SourceId.GitHubTopics => "GitHub Topics",
            _ => s.ToString(),
        };

        public static string Description(SourceId s) => s switch
        {
            SourceId.FreeTv => Lang.T("github.com/Free-TV/IPTV（配信放送）", "github.com/Free-TV/IPTV (free-to-air only)"),
            SourceId.Nexonic => Lang.T("github.com/nexonic-technologies/nexonic-iptv（公式配信のみ・1日3回確認）", "github.com/nexonic-technologies/nexonic-iptv (official streams only, checked 3 times a day)"),
            SourceId.IptvOrg => Lang.T("github.com/iptv-org/iptv（件数が最多・毎日更新）", "github.com/iptv-org/iptv (largest list, updated daily)"),
            SourceId.GitHubTopics => Lang.T("iptv / iptv-playlist / tv-channels の追加リスト（更新ごとに順次探索）", "Additional lists from iptv / iptv-playlist / tv-channels (discovered progressively on refresh)"),
            _ => "",
        };

        // ---- 国の一覧の取得元 ----
        public const string FreeTvListUrl = "https://api.github.com/repos/Free-TV/IPTV/contents/playlists";
        public const string IptvOrgListUrl = "https://api.github.com/repos/iptv-org/iptv/contents/streams";
        public const string NexonicListUrl = "https://nexonic-technologies.github.io/nexonic-iptv/playlists/index.json";

        // ---- 国別プレイリストの URL ----
        public static string FreeTvUrl(string name) => "https://raw.githubusercontent.com/Free-TV/IPTV/master/playlists/playlist_" + name + ".m3u8";
        public static string IptvOrgUrl(string code) => "https://iptv-org.github.io/iptv/countries/" + code + ".m3u";
        public static string NexonicUrl(string code) => "https://nexonic-technologies.github.io/nexonic-iptv/playlists/countries/" + code + ".m3u";

        private static readonly Regex KeyPattern = new(@"^[a-z0-9_]+$", RegexOptions.CultureInvariant);
        private static readonly Regex FreeTvFile = new(@"^playlist_([a-z0-9_]+)\.m3u8$", RegexOptions.CultureInvariant);
        private static readonly Regex IptvOrgFile = new(@"^([a-z]{2})(?:_[a-z0-9_]+)?\.m3u$", RegexOptions.CultureInvariant);

        public static bool IsValidKey(string key) => !string.IsNullOrEmpty(key) && KeyPattern.IsMatch(key);

        /// <summary>サイトの一覧ページ（JSON）から、国のキー（Free-TV は英語名、ほかは国コード）を取り出す。</summary>
        public static List<string> ParseList(SourceId s, string json)
        {
            var keys = new List<string>();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            switch (s)
            {
                case SourceId.FreeTv:
                case SourceId.IptvOrg:
                    if (root.ValueKind != JsonValueKind.Array) break;
                    foreach (var item in root.EnumerateArray())
                    {
                        if (item.TryGetProperty("type", out var t) && t.GetString() != "file") continue;
                        var name = item.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                        var m = (s == SourceId.FreeTv ? FreeTvFile : IptvOrgFile).Match(name);
                        if (m.Success) keys.Add(m.Groups[1].Value);
                    }
                    break;

                case SourceId.Nexonic:
                    if (!root.TryGetProperty("playlists", out var pls) || pls.ValueKind != JsonValueKind.Array) break;
                    foreach (var p in pls.EnumerateArray())
                    {
                        if (!p.TryGetProperty("kind", out var k) || k.GetString() != "country") continue;
                        var key = p.TryGetProperty("key", out var kk) ? kk.GetString() ?? "" : "";
                        long count = p.TryGetProperty("count", out var c) && c.TryGetInt64(out var cv) ? cv : 1;
                        if (count > 0 && key.Length == 2) keys.Add(key.ToLowerInvariant());
                    }
                    break;
            }
            return keys.Where(IsValidKey).Distinct().ToList();
        }

        public static string ListUrl(SourceId s) => s switch
        {
            SourceId.FreeTv => FreeTvListUrl,
            SourceId.IptvOrg => IptvOrgListUrl,
            _ => NexonicListUrl,
        };

        public static async Task<List<string>> FetchListAsync(HttpClient http, SourceId s, CancellationToken ct = default)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, ListUrl(s));
            if (s != SourceId.Nexonic) req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var res = await http.SendAsync(req, ct).ConfigureAwait(false);
            res.EnsureSuccessStatusCode();
            var keys = ParseList(s, await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            if (keys.Count == 0) throw new InvalidDataException(Lang.T("一覧が空でした", "The list was empty."));
            return keys;
        }

        // ---- 一覧の保存（サイトごとに1ファイル） ----
        private static string CachePath(string filesDir, SourceId s) => Path.Combine(filesDir, s switch
        {
            SourceId.FreeTv => "countries.txt",          // 以前の版と同じ名前
            SourceId.IptvOrg => "countries_iptvorg.txt",
            SourceId.GitHubTopics => "countries_topics.txt",
            _ => "countries_nexonic.txt",
        });

        /// <summary>保存した一覧が maxAge より新しいか（GitHub API の回数を節約するため、新しければ自動では取り直さない）。</summary>
        public static bool CacheIsFresh(string filesDir, SourceId s, TimeSpan maxAge)
        {
            var path = CachePath(filesDir, s);
            return File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < maxAge;
        }

        public static List<string>? LoadCached(string filesDir, SourceId s)
        {
            var path = CachePath(filesDir, s);
            if (!File.Exists(path)) return null;
            var keys = File.ReadAllLines(path, Encoding.UTF8).Select(x => x.Trim()).Where(IsValidKey).Distinct().ToList();
            return keys.Count > 0 ? keys : null;
        }

        public static void SaveCache(string filesDir, SourceId s, IEnumerable<string> keys)
        {
            Directory.CreateDirectory(filesDir);
            var path = CachePath(filesDir, s);
            var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp"; // 同時に保存してもぶつからないよう毎回別の名前
            File.WriteAllLines(tmp, keys.Where(IsValidKey), Encoding.UTF8);
            File.Move(tmp, path, true);
        }

        /// <summary>保存分 → 内蔵の一覧 の順で使う一覧を返す。</summary>
        public static List<string> LoadOrBuiltIn(string filesDir, SourceId s) =>
            LoadCached(filesDir, s) ?? BuiltIn(s).ToList();

        public static string[] BuiltIn(SourceId s) => s switch
        {
            SourceId.FreeTv => CountryCatalog.BuiltInKeys,
            SourceId.IptvOrg => BuiltInIptvOrg,
            SourceId.GitHubTopics => Array.Empty<string>(),
            _ => BuiltInNexonic,
        };

        // 初回起動でネットにつながらない時のための内蔵一覧（2026年12月時点）
        private static readonly string[] BuiltInIptvOrg =
            ("ad ae af ag al am ao ar at au aw az ba bb bd be bf bg bh bi bj bm bn bo bq br bs bw by bz ca cd cf cg ch ci cl cm cn co " +
             "cr cu cv cw cy cz de dj dk dm do dz ec ee eg eh er es et fi fj fm fo fr ga ge gf gh gl gm gn gp gq gr gt gu gy hk hn hr ht hu " +
             "id ie il in iq ir is it jm jo jp ke kg kh km kn kp kr kw kz la lb lc li lk lr lt lu lv ly ma mc md me mg mk ml mm mn mo mq mr " +
             "mt mu mv mw mx my mz na nc ne ng ni nl no np nz om pa pe pf pg ph pk pl pr ps pt py qa ro rs ru rw sa sd se sg si sk sl sm sn " +
             "so sr st sv sx sy td tg th tj tl tm tn tr tt tw tz ua ug uk us uy uz va vc ve vg vi vn ws xk ye yt za zm zw").Split(' ');

        private static readonly string[] BuiltInNexonic = BuiltInIptvOrg; // 内蔵分は iptv-org と同じ国で代用（無い国は取得時に飛ばす）
    }
}

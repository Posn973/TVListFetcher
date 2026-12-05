using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TVListFetcher.Core;

/// <summary>GitHub Topics の追加取得元。探索の続きと取得済みの国一覧を端末に保存する。</summary>
public static class TopicCatalog
{
    public const string UnknownKey = "x_topics_unknown";
    public static readonly string[] Topics = { "tv-channels", "iptv-playlist", "iptv" };
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly HashSet<string> Existing = new(StringComparer.OrdinalIgnoreCase)
        { "Free-TV/IPTV", "iptv-org/iptv", "nexonic-technologies/nexonic-iptv", "Shahrukhalid/nexonic-iptv" };

    public sealed class Playlist
    {
        public string Url { get; set; } = "";
        public string Hint { get; set; } = "";
        public List<string> Countries { get; set; } = new();
        public DateTime CheckedAt { get; set; }
    }

    public sealed class State
    {
        public Dictionary<string, int> Pages { get; set; } = new();
        public Dictionary<string, DateTime> Repositories { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public List<Playlist> Playlists { get; set; } = new();
        public List<string> Failures { get; set; } = new();
        public int Pending => Repositories.Count(r => r.Value == DateTime.MinValue)
            + Playlists.Count(p => p.Hint.Length == 0 && p.CheckedAt == DateTime.MinValue);
        public IEnumerable<string> Countries => Playlists.SelectMany(p =>
            p.Countries.Concat(p.Hint.Length > 0 ? new[] { p.Hint } : Array.Empty<string>())).Distinct();
    }

    private static string CachePath(string dir) => Path.Combine(dir, "github_topics_v1.json");

    /// <summary>前回の探索から maxAge 以上たったか（探索は GitHub API を多く使うので、自動では間をあける）。</summary>
    public static bool IsDue(string dir, TimeSpan maxAge)
    {
        var path = CachePath(dir);
        return !File.Exists(path) || DateTime.UtcNow - File.GetLastWriteTimeUtc(path) >= maxAge;
    }

    public static State Load(string dir)
    {
        try
        {
            var state = JsonSerializer.Deserialize<State>(File.ReadAllText(CachePath(dir)));
            if (state == null) return new();
            state.Repositories = new(state.Repositories, StringComparer.OrdinalIgnoreCase);
            return state;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    private static void Save(string dir, State state)
    {
        Directory.CreateDirectory(dir);
        var tmp = CachePath(dir) + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(state));
        File.Move(tmp, CachePath(dir), true);
    }

    public static List<string> ParseRepositories(string html)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match heading in Regex.Matches(html, @"<h3\b[^>]*>(.*?)</h3>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
            foreach (Match link in Regex.Matches(heading.Value, "href=[\"']/([A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)[\"']"))
                if (!link.Groups[1].Value.StartsWith("topics/")) result.Add(link.Groups[1].Value);
        return result.ToList();
    }

    public static bool HasNextPage(string html, int page)
    {
        html = WebUtility.HtmlDecode(html);
        if (Regex.IsMatch(html, $@"[?&]page={page + 1}(?:[&""'])")) return true;
        return Regex.Matches(html, @"<input\b[^>]*>", RegexOptions.IgnoreCase).Any(input =>
            Regex.IsMatch(input.Value, "\\bname=[\"']page[\"']", RegexOptions.IgnoreCase)
            && Regex.IsMatch(input.Value, $"\\bvalue=[\"']{page + 1}[\"']", RegexOptions.IgnoreCase));
    }

    public static string CountryHint(string path)
    {
        path = Uri.UnescapeDataString(path).Replace('\\', '/');
        var name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant().Replace(' ', '_');
        if (name.StartsWith("playlist_")) name = name[9..];
        if (IsoCountries.FromFreeTv.TryGetValue(name, out var country)) return country;
        // 国別ファイル jp.m3u / us-ca.m3u / cn_cctv.m3u。言語別の en.m3u などは国とみなさない。
        var match = Regex.Match(name, @"^([a-z]{2})(?:[-_].+)?$");
        if (match.Success && NormalizeCountry(match.Groups[1].Value) is { } code) return code;
        var parts = path.Split('/');
        for (int i = 0; i + 1 < parts.Length; i++)
            if (parts[i].Equals("countries", StringComparison.OrdinalIgnoreCase)
                && NormalizeCountry(parts[i + 1]) is { } folder) return folder;
        return "";
    }

    private static string? NormalizeCountry(string value)
    {
        value = value.ToLowerInvariant();
        if (value == "gb") value = "uk";
        return IsoCountries.Names.ContainsKey(value) ? value : null;
    }

    public static string CountryOf(M3uItem item, string hint)
    {
        var code = GenreCatalog.CountryOf(item);
        return code != GenreCatalog.UnknownCode ? code : hint.Length > 0 ? hint : UnknownKey;
    }

    public static List<M3uItem> ParsePlaylist(string text, string url)
    {
        text = text.TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        // HLS の映像断片・画質一覧はチャンネル一覧ではない。
        if ((!text.StartsWith("#EXTM3U", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("#EXTINF", StringComparison.OrdinalIgnoreCase))
            || Regex.IsMatch(text, @"(?im)^#EXT-X-")) return new();
        var result = new List<M3uItem>();
        foreach (var item in PlaylistMerger.Parse(text))
        {
            var separator = item.Url.IndexOf('|'); // Kodi形式のヘッダー指定をそのまま残す。
            var address = separator < 0 ? item.Url : item.Url[..separator];
            var options = separator < 0 ? "" : item.Url[separator..];
            if (!Uri.TryCreate(new Uri(url), address, out var uri)
                || uri.Scheme is not ("http" or "https" or "rtsp" or "rtmp" or "udp")) continue;
            var resolved = new M3uItem { Url = uri.AbsoluteUri + options };
            resolved.InfoLines.AddRange(item.InfoLines);
            result.Add(resolved);
        }
        return result;
    }

    private static string RawUrl(string repo, string path) => "https://raw.githubusercontent.com/" + repo
        + "/HEAD/" + string.Join("/", path.Split('/').Select(Uri.EscapeDataString));

    public static List<Playlist> ParseTree(string repo, string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("truncated", out var truncated) && truncated.GetBoolean())
            throw new InvalidDataException("GitHub tree was truncated: " + repo);
        return doc.RootElement.GetProperty("tree").EnumerateArray()
            .Where(x => x.GetProperty("type").GetString() == "blob")
            .Select(x => x.GetProperty("path").GetString()!)
            .Where(x => Regex.IsMatch(x, @"\.m3u8?$", RegexOptions.IgnoreCase))
            .Select(path => new Playlist { Url = RawUrl(repo, path), Hint = CountryHint(path) }).ToList();
    }

    public static List<Playlist> ParseReadme(string text)
    {
        return Regex.Matches(WebUtility.HtmlDecode(text), @"https?://[^\s<>""')\]]+", RegexOptions.IgnoreCase)
            .Select(m => m.Value.TrimEnd('.', ',', ';', '`'))
            .Where(url => Uri.TryCreate(url, UriKind.Absolute, out var u)
                && Regex.IsMatch(u.AbsolutePath, @"\.m3u8?$", RegexOptions.IgnoreCase))
            .Select(url => Regex.Replace(url, @"^https?://github\.com/([^/]+/[^/]+)/(?:blob|raw)/", "https://raw.githubusercontent.com/" + "$1/"))
            .Distinct(StringComparer.Ordinal)
            .Select(url => new Playlist { Url = url, Hint = CountryHint(new Uri(url).AbsolutePath) }).ToList();
    }

    // 応答のサイズを制限し、誤って巨大な動画や生成ファイルを読み込まない。
    public static async Task<string> GetTextAsync(HttpClient http, string url, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        const int maxBytes = 16 * 1024 * 1024;
        if (response.Content.Headers.ContentLength > maxBytes) throw new InvalidDataException("Response too large: " + url);
        await using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await input.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false)) > 0)
        {
            if (output.Length + read > maxBytes) throw new InvalidDataException("Response too large: " + url);
            output.Write(buffer, 0, read);
        }
        return System.Text.Encoding.UTF8.GetString(output.ToArray());
    }

    /// <summary>一度に3ページ・12リポジトリ・12総合リストまで。次回は保存した探索位置から続行。</summary>
    public static async Task<State> RefreshAsync(HttpClient http, string dir, CancellationToken ct = default)
    {
        await Gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var state = Load(dir);
            state.Failures.Clear();
            var started = DateTime.UtcNow;
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
            budget.CancelAfter(TimeSpan.FromSeconds(60));
            try
            {
                foreach (var topic in Topics)
                {
                    var page = state.Pages.GetValueOrDefault(topic, 1);
                    try
                    {
                        var html = await GetTextAsync(http, $"https://github.com/topics/{topic}?page={page}", budget.Token).ConfigureAwait(false);
                        var repos = ParseRepositories(html);
                        // GitHub のブロック画面や HTML 変更を「最終ページ」として保存しない。
                        if (repos.Count == 0) throw new InvalidDataException("No repository cards: " + topic);
                        foreach (var repo in repos.Where(r => !Existing.Contains(r))) state.Repositories.TryAdd(repo, DateTime.MinValue);
                        var hasNext = HasNextPage(html, page);
                        state.Pages[topic] = hasNext ? page + 1 : 1;
                    }
                    catch (Exception e) when (e is not OperationCanceledException) { state.Failures.Add(topic); }
                }

                var known = state.Playlists.ToDictionary(p => p.Url, StringComparer.Ordinal);
                void Add(IEnumerable<Playlist> playlists)
                {
                    foreach (var p in playlists)
                        if (known.TryAdd(p.Url, p)) state.Playlists.Add(p);
                }
                foreach (var repo in state.Repositories.OrderBy(r => r.Value)
                    .Where(r => r.Value < DateTime.UtcNow.AddDays(-7)).Take(12).Select(r => r.Key).ToList())
                {
                    // 総合リストの国判定にも時間を残す。未探索の取得元は次回に回す。
                    if (DateTime.UtcNow - started > TimeSpan.FromSeconds(30)) break;
                    try
                    {
                        var json = await GetTextAsync(http, $"https://api.github.com/repos/{repo}/git/trees/HEAD?recursive=1", budget.Token).ConfigureAwait(false);
                        Add(ParseTree(repo, json));
                        using var tree = JsonDocument.Parse(json);
                        var readme = tree.RootElement.GetProperty("tree").EnumerateArray()
                            .Select(x => x.GetProperty("path").GetString()!)
                            .FirstOrDefault(p => p.Equals("README.md", StringComparison.OrdinalIgnoreCase));
                        if (readme != null)
                            Add(ParseReadme(await GetTextAsync(http, RawUrl(repo, readme), budget.Token).ConfigureAwait(false)));
                        state.Repositories[repo] = DateTime.UtcNow;
                    }
                    catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                    { state.Failures.Add("GitHub API (rate limit)"); break; }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                        state.Failures.Add(repo);
                        // 壊れたリポジトリで後続の探索が止まらないよう、翌日再試行する。
                        state.Repositories[repo] = DateTime.UtcNow.AddDays(-6);
                    }
                }
                foreach (var p in state.Playlists.Where(p => p.Hint.Length == 0)
                    .OrderBy(p => p.CheckedAt).Where(p => p.CheckedAt < DateTime.UtcNow.AddDays(-1)).Take(12))
                {
                    try
                    {
                        var items = ParsePlaylist(await GetTextAsync(http, p.Url, budget.Token).ConfigureAwait(false), p.Url);
                        p.Countries = items.Select(i => CountryOf(i, p.Hint)).Distinct().ToList();
                    }
                    catch (Exception e) when (e is not OperationCanceledException) { state.Failures.Add(p.Url); }
                    p.CheckedAt = DateTime.UtcNow;
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { state.Failures.Add("Time limit (will resume)"); }
            Save(dir, state);
            ct.ThrowIfCancellationRequested();
            return state;
        }
        finally { Gate.Release(); }
    }

    public static async Task<(List<M3uItem> Items, List<string> Failed)> FetchCountryAsync(
        HttpClient http, State state, string country, CancellationToken ct = default)
    {
        using var slots = new SemaphoreSlim(4);
        var candidates = state.Playlists.Where(p => p.Hint == country || p.Countries.Contains(country)).ToList();
        var results = await Task.WhenAll(candidates.Select(async p =>
        {
            await slots.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var all = ParsePlaylist(await GetTextAsync(http, p.Url, ct).ConfigureAwait(false), p.Url);
                if (all.Count == 0) return (Items: new List<M3uItem>(), Failed: p.Url);
                return (Items: all.Where(i => CountryOf(i, p.Hint) == country).ToList(), Failed: (string?)null);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { return (Items: new List<M3uItem>(), Failed: (string?)p.Url); }
            finally { slots.Release(); }
        })).ConfigureAwait(false);
        return (PlaylistMerger.Merge(results.Select(r => r.Items)), results.Where(r => r.Failed != null).Select(r => r.Failed!).ToList());
    }
}

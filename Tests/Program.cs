using TVListFetcher.Core;
using System.Net;
using System.Text.Json;

int assertions = 0;
void Check(bool ok, string name) { if (!ok) throw new Exception(name); assertions++; }
const string mixed = "#EXTM3U\n#EXTINF:-1 tvg-id=\"NHK.jp\",NHK\nhttps://streams.example/JP\n#EXTINF:-1 tvg-country=\"US\",News\nhttps://streams.example/US\n#EXTINF:-1,Unknown\nhttps://streams.example/unknown\n";
const string root = "https://raw.githubusercontent.com/owner/repo/HEAD/";
var cards = "<h3><a href='/owner/repo'>repo</a></h3><h3><a href=\"/owner/repo\">again</a></h3><a href='/irrelevant/repo'>outside</a>";
Check(TopicCatalog.ParseRepositories(cards).SequenceEqual(new[] { "owner/repo" }), "repository cards and duplicate topics");
Check(TopicCatalog.HasNextPage("<input name=\"page\" type=\"hidden\" value=\"2\">", 1), "GitHub Load more form");
Check(TopicCatalog.HasNextPage("<input value='3' name='page'>", 2), "form attribute order");
Check(!TopicCatalog.HasNextPage(cards, 2), "last topic page");
Check(TopicCatalog.CountryHint("playlists/playlist_japan.m3u8") == "jp", "country name");
Check(TopicCatalog.CountryHint("output/GB-wls.M3U") == "uk", "regional country and GB alias");
Check(TopicCatalog.CountryHint("languages/en.m3u") == "", "language is not a country");
Check(TopicCatalog.CountryHint("all.m3u") == "", "mixed file");
var items = TopicCatalog.ParsePlaylist(mixed, root + "all.m3u");
Check(items.Count == 3, "playlist entries");
Check(TopicCatalog.CountryOf(items[0], "") == "jp", "tvg-id country");
Check(TopicCatalog.CountryOf(items[1], "jp") == "us", "metadata takes priority");
Check(TopicCatalog.CountryOf(items[2], "") == TopicCatalog.UnknownKey, "unknown preserved");
Check(TopicCatalog.CountryOf(items[2], "jp") == "jp", "filename fallback");
Check(TopicCatalog.ParsePlaylist("#EXTM3U\n#EXT-X-TARGETDURATION:6\n#EXTINF:6,\nx.ts", root + "hls.m3u8").Count == 0, "reject HLS segments");
Check(TopicCatalog.ParsePlaylist("<html>error</html>", root + "error.m3u").Count == 0, "reject HTML");
Check(TopicCatalog.ParsePlaylist("\uFEFF  \n#EXTINF:-1,relative\n../live.m3u8", root + "nested/list.m3u")[0].Url == root + "live.m3u8", "BOM/headerless/relative URL");
Check(TopicCatalog.ParsePlaylist("#EXTM3U\n#EXTINF:-1,Kodi\nhttps://example.com/live|User-Agent=My%20Player", root + "all.m3u")[0].Url.EndsWith("|User-Agent=My%20Player"), "Kodi header options preserved");
var links = TopicCatalog.ParseReadme("[file](https://github.com/a/b/blob/main/jp.m3u)\nhttps://example.com/list.m3u?token=x&amp;y=z\nhttps://example.com/index.html");
Check(links.Count == 2 && links[0].Url == "https://raw.githubusercontent.com/a/b/main/jp.m3u", "README raw conversion");
Check(links[1].Url.EndsWith("token=x&y=z"), "README query preservation");
var tree = "{\"truncated\":false,\"tree\":[{\"type\":\"blob\",\"path\":\"output/jp.m3u\"},{\"type\":\"blob\",\"path\":\"all.m3u8\"},{\"type\":\"tree\",\"path\":\"test.m3u\"}]}";
Check(TopicCatalog.ParseTree("owner/repo", tree).Count == 2, "recursive tree files");
try { TopicCatalog.ParseTree("owner/repo", tree.Replace("false", "true")); Check(false, "truncated tree must fail"); } catch (InvalidDataException) { assertions++; }
var dedup = PlaylistMerger.Merge(new[] { PlaylistMerger.Parse("https://EXAMPLE.com/A\nhttps://example.com/A\nhttps://example.com/a\nhttps://example.com/A/\nhttps://example.com/A?x=A\nhttps://example.com/A?x=a") });
Check(dedup.Count == 5, "URL identity preserves path/query case and trailing slash");
var unified = UnifiedCatalog.Build(new[] { "japan" }, new[] { "jp" }, new[] { "jp" }, new[] { "jp", TopicCatalog.UnknownKey });
Check(unified.Count == 2, "country merging across four sources");
Check(unified.Single(x => x.Key == TopicCatalog.UnknownKey).SortGroup == 2, "unknown country display");

var cache = Path.Combine(Path.GetTempPath(), "tvlf-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(cache);
var requests = new List<string>();
using var http = new HttpClient(new Handler(url =>
{
    requests.Add(url);
    if (url.Contains("github.com/topics/")) return Ok(cards + "<input name='page' type='hidden' value='2'>");
    if (url.Contains("/git/trees/HEAD")) return Ok(tree);
    if (url.EndsWith("all.m3u8")) return Ok(mixed);
    if (url.EndsWith("jp.m3u")) return Ok("#EXTM3U\n#EXTINF:-1,Japan\nhttps://streams.example/JP");
    return new HttpResponseMessage(HttpStatusCode.NotFound);
}));
var state = await TopicCatalog.RefreshAsync(http, cache);
Check(state.Repositories.Count == 1, "deduplicate repositories across topics");
Check(state.Pages.Values.All(p => p == 2), "pagination saved");
Check(state.Countries.Order().SequenceEqual(new[] { "jp", "us", TopicCatalog.UnknownKey }.Order()), "mixed country indexing");
var fetched = await TopicCatalog.FetchCountryAsync(http, state, "jp");
Check(fetched.Items.Count == 1 && fetched.Items[0].Url.EndsWith("/JP"), "fetch selected country and deduplicate");
Check(TopicCatalog.Load(cache).Countries.Count() == 3, "restart cache");
using var failedHttp = new HttpClient(new Handler(url => url.Contains("/topics/")
    ? Ok(cards) : new HttpResponseMessage(HttpStatusCode.Forbidden)));
state.Repositories["blocked/repo"] = DateTime.MinValue;
File.WriteAllText(Path.Combine(cache, "github_topics_v1.json"), JsonSerializer.Serialize(state));
var partial = await TopicCatalog.RefreshAsync(failedHttp, cache);
Check(partial.Failures.Any(x => x.Contains("rate limit")) && partial.Countries.Contains("jp"), "rate limit preserves cache and resume cursor");
state.Playlists.Add(new TopicCatalog.Playlist { Url = root + "broken.m3u", Hint = "jp" });
var fallback = await TopicCatalog.FetchCountryAsync(http, state, "jp");
Check(fallback.Items.Count == 1 && fallback.Failed.Count == 1, "partial download failure");
Console.WriteLine($"PASS: {assertions} assertions");

if (args.Contains("--live"))
{
    using var live = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
    live.DefaultRequestHeaders.UserAgent.ParseAdd("TVListFetcher/1.0.3");
    var liveDir = Path.Combine(Environment.CurrentDirectory, "work", "live-check");
    var discovered = await TopicCatalog.RefreshAsync(live, liveDir);
    Console.WriteLine($"LIVE: repositories={discovered.Repositories.Count}, lists={discovered.Playlists.Count}, countries={discovered.Countries.Count()}, failures={string.Join(", ", discovered.Failures)}");
    Console.WriteLine("LIVE next pages: " + JsonSerializer.Serialize(discovered.Pages));
    var japan = await TopicCatalog.FetchCountryAsync(live, discovered, "jp");
    Console.WriteLine($"LIVE Japan: channels={japan.Items.Count}, failed lists={japan.Failed.Count}");
    Check(japan.Items.Count > 0, "live Japan download");
}

static HttpResponseMessage Ok(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text) };
sealed class Handler(Func<string, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        => Task.FromResult(respond(request.RequestUri!.AbsoluteUri));
}

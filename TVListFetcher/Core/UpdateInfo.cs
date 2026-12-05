using System;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TVListFetcher.Core
{
    /// <summary>
    /// 自動更新の判定。GitHub Releases の最新版から
    /// 「TVListFetcher-1.0.1.apk」のような名前のファイルを探し、版番号を比べる。
    /// </summary>
    public sealed class UpdateInfo
    {
        public const string LatestReleaseApi = "https://api.github.com/repos/Posn973/TVListFetcher/releases/latest";

        /// <summary>
        /// GitHub API を使わない確認用のページ。開くと最新版のタグ（…/releases/tag/v1.0.4）へ転送される。
        /// GitHub API は回線ごとに1時間60回までで、ほかの取得と合わせて上限に達しやすいため、こちらを先に使う。
        /// </summary>
        public const string LatestReleasePage = "https://github.com/Posn973/TVListFetcher/releases/latest";
        private const string DownloadBase = "https://github.com/Posn973/TVListFetcher/releases/download/";

        private static readonly Regex TagUrlPattern =
            new(@"/releases/tag/([^/?#]+)/?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private static readonly Regex VersionPattern = new(@"^\d+(?:\.\d+){1,3}$", RegexOptions.CultureInvariant);

        /// <summary>転送先のタグの URL（…/releases/tag/v1.0.4）から版と apk の URL を作る。タグでなければ null。</summary>
        public static UpdateInfo? FromTagUrl(string url)
        {
            var m = TagUrlPattern.Match(url ?? "");
            if (!m.Success) return null;
            var tag = Uri.UnescapeDataString(m.Groups[1].Value);
            var version = tag.TrimStart('v', 'V');
            if (!VersionPattern.IsMatch(version)) return null;
            var name = $"TVListFetcher-{version}.apk";
            return new UpdateInfo
            {
                Version = version,
                AssetName = name,
                DownloadUrl = DownloadBase + Uri.EscapeDataString(tag) + "/" + name,
                Size = 0, // 分からない（中身の版番号の確認で代わりに確かめる）
            };
        }

        private static readonly Regex AssetPattern =
            new(@"^TVListFetcher-(\d+(?:\.\d+){1,3})\.apk$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        public string Version { get; init; } = "";
        public string AssetName { get; init; } = "";
        public string DownloadUrl { get; init; } = "";
        public long Size { get; init; }

        /// <summary>releases/latest の JSON から apk を探す。見つからなければ null。</summary>
        public static UpdateInfo? ParseLatestRelease(string json)
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
                return null;
            UpdateInfo? best = null;
            foreach (var a in assets.EnumerateArray())
            {
                var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                var m = AssetPattern.Match(name);
                if (!m.Success) continue;
                var url = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
                if (!url.StartsWith("https://", StringComparison.Ordinal)) continue;
                long size = a.TryGetProperty("size", out var s) && s.TryGetInt64(out var sv) ? sv : 0;
                var cand = new UpdateInfo { Version = m.Groups[1].Value, AssetName = name, DownloadUrl = url, Size = size };
                if (best == null || CompareVersions(cand.Version, best.Version) > 0) best = cand;
            }
            return best;
        }

        /// <summary>「1.0.2」形式の比較。a が新しければ正の値。</summary>
        public static int CompareVersions(string a, string b)
        {
            var pa = Split(a);
            var pb = Split(b);
            for (int i = 0; i < Math.Max(pa.Length, pb.Length); i++)
            {
                int x = i < pa.Length ? pa[i] : 0;
                int y = i < pb.Length ? pb[i] : 0;
                if (x != y) return x.CompareTo(y);
            }
            return 0;
        }

        private static int[] Split(string v)
        {
            var parts = (v ?? "").Trim().TrimStart('v', 'V').Split('.');
            var r = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                var digits = Regex.Match(parts[i], @"^\d+").Value;
                r[i] = int.TryParse(digits, out var n) ? n : 0;
            }
            return r;
        }
    }
}

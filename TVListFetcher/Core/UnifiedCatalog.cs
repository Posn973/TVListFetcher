using System;
using System.Collections.Generic;
using System.Linq;

namespace TVListFetcher.Core
{
    /// <summary>
    /// 3サイトの国の一覧を、国ごとに1件にまとめる。
    ///   キー：国コード（jp など）。Free-TV だけにある区分（usa_vod、zz_news_en など）は「x_ + 元の名前」。
    /// </summary>
    public static class UnifiedCatalog
    {
        public const string ExtraPrefix = "x_";

        public static List<CountryEntry> Build(
            IEnumerable<string>? freeTv, IEnumerable<string>? nexonic, IEnumerable<string>? iptvOrg,
            IEnumerable<string>? topics = null)
        {
            var ft = new Dictionary<string, List<string>>();   // キー → Free-TV の名前（香港のように2つある国もある）
            var nx = new HashSet<string>();
            var io = new HashSet<string>();

            foreach (var name in freeTv ?? Enumerable.Empty<string>())
            {
                if (GenreCatalog.FreeTvNamesInGenres.Contains(name)) continue; // ニュース・映画などはジャンルのほうへ
                var key = IsoCountries.FromFreeTv.TryGetValue(name, out var code) ? code : ExtraPrefix + name;
                if (!ft.TryGetValue(key, out var list)) ft[key] = list = new List<string>();
                list.Add(name);
            }
            foreach (var c in nexonic ?? Enumerable.Empty<string>()) nx.Add(c);
            foreach (var c in iptvOrg ?? Enumerable.Empty<string>()) io.Add(c);

            var keys = ft.Keys.Concat(nx).Concat(io).Concat(topics ?? Enumerable.Empty<string>()).Distinct();
            var result = new List<CountryEntry>();
            foreach (var key in keys)
            {
                ft.TryGetValue(key, out var ftNames);
                var baseEntry = DescribeKey(key, ftNames);
                result.Add(new CountryEntry
                {
                    Key = key,
                    Display = baseEntry.Display,
                    SortGroup = baseEntry.SortGroup,
                    SortKey = baseEntry.SortKey,
                    FreeTvNames = (IReadOnlyList<string>?)ftNames?.OrderBy(n => n, StringComparer.Ordinal).ToList() ?? Array.Empty<string>(),
                    NexonicCode = nx.Contains(key) ? key : null,
                    IptvOrgCode = io.Contains(key) ? key : null,
                });
            }
            return result;
        }

        /// <summary>キーから表示名などを決める（サイトの情報がまだ無いお気に入りの表示にも使う）。</summary>
        public static CountryEntry DescribeKey(string key, IReadOnlyList<string>? freeTvNames = null)
        {
            if (key == TopicCatalog.UnknownKey)
                return new CountryEntry { Key = key, Display = Lang.T("国不明", "Unknown country"), SortGroup = 2, SortKey = "zz_topics_unknown" };
            if (key.StartsWith(ExtraPrefix, StringComparison.Ordinal))
            {
                var d = CountryNames.Describe(key.Substring(ExtraPrefix.Length));
                return new CountryEntry { Key = key, Display = d.Display, SortGroup = d.SortGroup, SortKey = d.SortKey };
            }
            if (IsoCountries.TryGet(key, out var name, out var sortKey))
                return new CountryEntry { Key = key, Display = name, SortGroup = 0, SortKey = sortKey };
            if (freeTvNames != null && freeTvNames.Count > 0)
            {
                var d = CountryNames.Describe(freeTvNames[0]);
                return new CountryEntry { Key = key, Display = d.Display, SortGroup = d.SortGroup, SortKey = d.SortKey };
            }
            // 対応表にない国：国コードを大文字で（「その他」の行に入る）
            return new CountryEntry { Key = key, Display = key.ToUpperInvariant(), SortGroup = 1, SortKey = key };
        }

        /// <summary>以前の版のお気に入り（Free-TV の英語名）を新しいキーに置き換える。</summary>
        public static string MigrateKey(string oldKey)
        {
            if (GenreCatalog.MigrateOldMusicKey(oldKey) is { } music) return music;   // m_jp → g_music_jp
            if (oldKey.Length == 2 || oldKey.StartsWith(ExtraPrefix, StringComparison.Ordinal)
                || GenreCatalog.IsGenreKey(oldKey)) return oldKey;
            return IsoCountries.FromFreeTv.TryGetValue(oldKey, out var code) ? code : ExtraPrefix + oldKey;
        }

        /// <summary>この国を取得する URL（有効なサイトだけ、優先順）。</summary>
        public static List<(SourceId Source, string Url)> SourceUrls(CountryEntry e, Func<SourceId, bool> enabled)
        {
            var list = new List<(SourceId, string)>();
            if (enabled(SourceId.FreeTv))
                foreach (var n in e.FreeTvNames) list.Add((SourceId.FreeTv, Sources.FreeTvUrl(n)));
            if (enabled(SourceId.Nexonic) && e.NexonicCode != null) list.Add((SourceId.Nexonic, Sources.NexonicUrl(e.NexonicCode)));
            if (enabled(SourceId.IptvOrg) && e.IptvOrgCode != null) list.Add((SourceId.IptvOrg, Sources.IptvOrgUrl(e.IptvOrgCode)));
            return list;
        }
    }
}

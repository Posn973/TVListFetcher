using System;
using System.Collections.Generic;
using System.Linq;

namespace TVListFetcher.Core
{
    /// <summary>一覧に表示する1件（国・地域）。</summary>
    public sealed class CountryEntry
    {
        public string Key { get; init; } = "";
        /// <summary>画面に出す名前（例：日本、アメリカ合衆国 ＞ VOD）。</summary>
        public string Display { get; init; } = "";
        /// <summary>並び順のグループ。0=日本語名あり、1=対応表にない国、2=その他（zz_）。</summary>
        public int SortGroup { get; init; }
        /// <summary>五十音順に並べるための読み（ひらがな）。</summary>
        public string SortKey { get; init; } = "";

        // ---- どのサイトから取れるか（3サイトをまとめた一覧で使う） ----
        /// <summary>Free-TV のファイル名（香港のように2つある国もある）。</summary>
        public IReadOnlyList<string> FreeTvNames { get; init; } = Array.Empty<string>();
        public string? NexonicCode { get; init; }
        public string? IptvOrgCode { get; init; }

        public override string ToString() => Display;
    }

    /// <summary>
    /// Free-TV/IPTV のファイル名（playlist_xxx.m3u8 の xxx）を日本語名に変換する対応表。
    /// 対応表にない国はファイル名の表記のまま表示する。
    /// 「国_地域」の形（例：usa_vod）は「国 ＞ 地域」として表示する。
    /// </summary>
    public static class CountryNames
    {
        // key → (日本語名, 読み)。読みは長音「ー」を使わず母音で書く（並び順を安定させるため）。
        private static readonly Dictionary<string, (string Name, string Yomi)> Map = new()
        {
            ["albania"] = ("アルバニア", "あるばにあ"),
            ["algeria"] = ("アルジェリア", "あるじぇりあ"),
            ["andorra"] = ("アンドラ", "あんどら"),
            ["argentina"] = ("アルゼンチン", "あるぜんちん"),
            ["armenia"] = ("アルメニア", "あるめにあ"),
            ["australia"] = ("オーストラリア", "おおすとらりあ"),
            ["austria"] = ("オーストリア", "おおすとりあ"),
            ["azerbaijan"] = ("アゼルバイジャン", "あぜるばいじゃん"),
            ["bahrain"] = ("バーレーン", "ばあれえん"),
            ["bangladesh"] = ("バングラデシュ", "ばんぐらでしゅ"),
            ["belarus"] = ("ベラルーシ", "べらるうし"),
            ["belgium"] = ("ベルギー", "べるぎい"),
            ["bolivia"] = ("ボリビア", "ぼりびあ"),
            ["bosnia_and_herzegovina"] = ("ボスニア・ヘルツェゴビナ", "ぼすにあへるつぇごびな"),
            ["brazil"] = ("ブラジル", "ぶらじる"),
            ["bulgaria"] = ("ブルガリア", "ぶるがりあ"),
            ["cambodia"] = ("カンボジア", "かんぼじあ"),
            ["canada"] = ("カナダ", "かなだ"),
            ["chad"] = ("チャド", "ちゃど"),
            ["chile"] = ("チリ", "ちり"),
            ["china"] = ("中国", "ちゅうごく"),
            ["colombia"] = ("コロンビア", "ころんびあ"),
            ["costa_rica"] = ("コスタリカ", "こすたりか"),
            ["croatia"] = ("クロアチア", "くろあちあ"),
            ["cuba"] = ("キューバ", "きゅうば"),
            ["cyprus"] = ("キプロス", "きぷろす"),
            ["czech_republic"] = ("チェコ", "ちぇこ"),
            ["denmark"] = ("デンマーク", "でんまあく"),
            ["dominican_republic"] = ("ドミニカ共和国", "どみにかきょうわこく"),
            ["ecuador"] = ("エクアドル", "えくあどる"),
            ["egypt"] = ("エジプト", "えじぷと"),
            ["el_salvador"] = ("エルサルバドル", "えるさるばどる"),
            ["estonia"] = ("エストニア", "えすとにあ"),
            ["ethiopia"] = ("エチオピア", "えちおぴあ"),
            ["faroe_islands"] = ("フェロー諸島", "ふぇろおしょとう"),
            ["finland"] = ("フィンランド", "ふぃんらんど"),
            ["france"] = ("フランス", "ふらんす"),
            ["georgia"] = ("ジョージア", "じょおじあ"),
            ["germany"] = ("ドイツ", "どいつ"),
            ["ghana"] = ("ガーナ", "があな"),
            ["greece"] = ("ギリシャ", "ぎりしゃ"),
            ["greenland"] = ("グリーンランド", "ぐりいんらんど"),
            ["guatemala"] = ("グアテマラ", "ぐあてまら"),
            ["honduras"] = ("ホンジュラス", "ほんじゅらす"),
            ["hong_kong"] = ("香港", "ほんこん"),
            ["hongkong"] = ("香港（hongkong）", "ほんこん2"),
            ["hungary"] = ("ハンガリー", "はんがりい"),
            ["iceland"] = ("アイスランド", "あいすらんど"),
            ["india"] = ("インド", "いんど"),
            ["indonesia"] = ("インドネシア", "いんどねしあ"),
            ["iran"] = ("イラン", "いらん"),
            ["iraq"] = ("イラク", "いらく"),
            ["ireland"] = ("アイルランド", "あいるらんど"),
            ["israel"] = ("イスラエル", "いすらえる"),
            ["italy"] = ("イタリア", "いたりあ"),
            ["jamaica"] = ("ジャマイカ", "じゃまいか"),
            ["japan"] = ("日本", "にほん"),
            ["jordan"] = ("ヨルダン", "よるだん"),
            ["kazakhstan"] = ("カザフスタン", "かざふすたん"),
            ["kenya"] = ("ケニア", "けにあ"),
            ["korea"] = ("韓国", "かんこく"),
            ["south_korea"] = ("韓国", "かんこく"),
            ["kosovo"] = ("コソボ", "こそぼ"),
            ["kuwait"] = ("クウェート", "くうぇえと"),
            ["kyrgyzstan"] = ("キルギス", "きるぎす"),
            ["latvia"] = ("ラトビア", "らとびあ"),
            ["lebanon"] = ("レバノン", "ればのん"),
            ["libya"] = ("リビア", "りびあ"),
            ["liechtenstein"] = ("リヒテンシュタイン", "りひてんしゅたいん"),
            ["lithuania"] = ("リトアニア", "りとあにあ"),
            ["luxembourg"] = ("ルクセンブルク", "るくせんぶるく"),
            ["macau"] = ("マカオ", "まかお"),
            ["malaysia"] = ("マレーシア", "まれえしあ"),
            ["malta"] = ("マルタ", "まるた"),
            ["mexico"] = ("メキシコ", "めきしこ"),
            ["moldova"] = ("モルドバ", "もるどば"),
            ["monaco"] = ("モナコ", "もなこ"),
            ["mongolia"] = ("モンゴル", "もんごる"),
            ["montenegro"] = ("モンテネグロ", "もんてねぐろ"),
            ["morocco"] = ("モロッコ", "もろっこ"),
            ["nepal"] = ("ネパール", "ねぱある"),
            ["netherlands"] = ("オランダ", "おらんだ"),
            ["new_zealand"] = ("ニュージーランド", "にゅうじいらんど"),
            ["nicaragua"] = ("ニカラグア", "にからぐあ"),
            ["nigeria"] = ("ナイジェリア", "ないじぇりあ"),
            ["north_korea"] = ("北朝鮮", "きたちょうせん"),
            ["north_macedonia"] = ("北マケドニア", "きたまけどにあ"),
            ["norway"] = ("ノルウェー", "のるうぇえ"),
            ["oman"] = ("オマーン", "おまあん"),
            ["pakistan"] = ("パキスタン", "ぱきすたん"),
            ["palestine"] = ("パレスチナ", "ぱれすちな"),
            ["panama"] = ("パナマ", "ぱなま"),
            ["paraguay"] = ("パラグアイ", "ぱらぐあい"),
            ["peru"] = ("ペルー", "ぺるう"),
            ["philippines"] = ("フィリピン", "ふぃりぴん"),
            ["poland"] = ("ポーランド", "ぽおらんど"),
            ["portugal"] = ("ポルトガル", "ぽるとがる"),
            ["puerto_rico"] = ("プエルトリコ", "ぷえるとりこ"),
            ["qatar"] = ("カタール", "かたある"),
            ["romania"] = ("ルーマニア", "るうまにあ"),
            ["russia"] = ("ロシア", "ろしあ"),
            ["san_marino"] = ("サンマリノ", "さんまりの"),
            ["saudi_arabia"] = ("サウジアラビア", "さうじあらびあ"),
            ["serbia"] = ("セルビア", "せるびあ"),
            ["singapore"] = ("シンガポール", "しんがぽおる"),
            ["slovakia"] = ("スロバキア", "すろばきあ"),
            ["slovenia"] = ("スロベニア", "すろべにあ"),
            ["somalia"] = ("ソマリア", "そまりあ"),
            ["south_africa"] = ("南アフリカ", "みなみあふりか"),
            ["spain"] = ("スペイン", "すぺいん"),
            ["sri_lanka"] = ("スリランカ", "すりらんか"),
            ["sudan"] = ("スーダン", "すうだん"),
            ["sweden"] = ("スウェーデン", "すうぇえでん"),
            ["switzerland"] = ("スイス", "すいす"),
            ["syria"] = ("シリア", "しりあ"),
            ["taiwan"] = ("台湾", "たいわん"),
            ["thailand"] = ("タイ", "たい"),
            ["trinidad"] = ("トリニダード・トバゴ", "とりにだあどとばご"),
            ["trinidad_and_tobago"] = ("トリニダード・トバゴ", "とりにだあどとばご"),
            ["tunisia"] = ("チュニジア", "ちゅにじあ"),
            ["turkey"] = ("トルコ", "とるこ"),
            ["turkmenistan"] = ("トルクメニスタン", "とるくめにすたん"),
            ["uk"] = ("イギリス", "いぎりす"),
            ["ukraine"] = ("ウクライナ", "うくらいな"),
            ["united_arab_emirates"] = ("アラブ首長国連邦", "あらぶしゅちょうこくれんぽう"),
            ["uruguay"] = ("ウルグアイ", "うるぐあい"),
            ["usa"] = ("アメリカ合衆国", "あめりかがっしゅうこく"),
            ["uzbekistan"] = ("ウズベキスタン", "うずべきすたん"),
            ["venezuela"] = ("ベネズエラ", "べねずえら"),
            ["vietnam"] = ("ベトナム", "べとなむ"),
            ["yemen"] = ("イエメン", "いえめん"),
        };

        // 地域・区分の日本語名（国_xxx や zz_xxx の xxx 部分）
        private static readonly Dictionary<string, string> SubNames = new()
        {
            ["vod"] = "VOD",
            ["documentaries"] = "ドキュメンタリー",
            ["movies"] = "映画",
            ["music"] = "音楽",
            ["news"] = "ニュース",
            ["sports"] = "スポーツ",
            ["kids"] = "キッズ",
            ["radio"] = "ラジオ",
        };

        private static readonly Dictionary<string, string> LangNames = new()
        {
            ["ar"] = "アラビア語",
            ["de"] = "ドイツ語",
            ["en"] = "英語",
            ["es"] = "スペイン語",
            ["fr"] = "フランス語",
            ["it"] = "イタリア語",
            ["ja"] = "日本語",
            ["pt"] = "ポルトガル語",
            ["ru"] = "ロシア語",
            ["zh"] = "中国語",
        };

        public const string Separator = " ＞ ";

        /// <summary>ファイル名のキーから表示用の情報を作る。</summary>
        public static CountryEntry Describe(string key)
        {
            // 1) 対応表にそのままある
            if (Map.TryGetValue(key, out var hit))
                return new CountryEntry { Key = key, Display = hit.Name, SortGroup = 0, SortKey = hit.Yomi };

            // 2) zz_ で始まるもの（国ではない区分。例：zz_news_en → その他 ＞ ニュース（英語））
            if (key.StartsWith("zz_", StringComparison.Ordinal))
            {
                var rest = key.Substring(3);
                return new CountryEntry
                {
                    Key = key,
                    Display = "その他" + Separator + DescribeSub(rest),
                    SortGroup = 2,
                    SortKey = rest,
                };
            }

            // 3) 「国_地域」の形（一番長く一致する国名を探す。例：usa_vod → アメリカ合衆国 ＞ VOD）
            var parts = key.Split('_');
            for (int n = parts.Length - 1; n >= 1; n--)
            {
                var baseKey = string.Join("_", parts.Take(n));
                if (Map.TryGetValue(baseKey, out var b))
                {
                    var sub = string.Join("_", parts.Skip(n));
                    return new CountryEntry
                    {
                        Key = key,
                        Display = b.Name + Separator + DescribeSub(sub),
                        SortGroup = 0,
                        // 国の直後に並ぶように「読み + 区切り + 地域」
                        SortKey = b.Yomi + "\u0001" + sub,
                    };
                }
            }

            // 4) 対応表にない国：ファイル名の表記のまま
            return new CountryEntry
            {
                Key = key,
                Display = key.Replace('_', ' '),
                SortGroup = 1,
                SortKey = key,
            };
        }

        private static string DescribeSub(string sub)
        {
            var parts = sub.Split('_');
            if (parts.Length == 0) return sub;

            // 末尾が言語コードなら「（英語）」のように付ける
            string? lang = null;
            if (parts.Length >= 2 && LangNames.TryGetValue(parts[^1], out var ln))
            {
                lang = ln;
                parts = parts.Take(parts.Length - 1).ToArray();
            }

            var body = string.Join("_", parts);
            var name = SubNames.TryGetValue(body, out var sn) ? sn : body.Replace('_', ' ');
            return lang == null ? name : $"{name}（{lang}）";
        }

        // ---------------- 行（あ行・か行…）で分ける ----------------

        /// <summary>行の名前。最後の「その他」には、国ではない区分と対応表にない国を入れる。</summary>
        public static readonly string[] RowLabels =
            { "あ行", "か行", "さ行", "た行", "な行", "は行", "ま行", "や行", "ら行", "わ行", "その他" };

        public const int OtherRow = 10;

        // 濁音・半濁音・小さい字も、元の行に入れる（例：ブラジル → は行）
        private static readonly string[] RowChars =
        {
            "あいうえおぁぃぅぇぉゔ",
            "かきくけこがぎぐげごゕゖ",
            "さしすせそざじずぜぞ",
            "たちつてとだぢづでどっ",
            "なにぬねの",
            "はひふへほばびぶべぼぱぴぷぺぽ",
            "まみむめも",
            "やゆよゃゅょ",
            "らりるれろ",
            "わをんゎ",
        };

        /// <summary>その国がどの行に入るか（0=あ行 … 9=わ行、10=その他）。</summary>
        public static int RowOf(CountryEntry e)
        {
            if (e.SortGroup != 0 || string.IsNullOrEmpty(e.SortKey)) return OtherRow;
            var c = e.SortKey[0];
            for (int i = 0; i < RowChars.Length; i++)
                if (RowChars[i].IndexOf(c) >= 0) return i;
            return OtherRow;
        }

        /// <summary>五十音順（日本語名あり → 対応表にない国 → その他）に並べる。</summary>
        public static List<CountryEntry> SortEntries(IEnumerable<CountryEntry> entries) =>
            entries
                .OrderBy(e => e.SortGroup)
                .ThenBy(e => e.SortKey, StringComparer.Ordinal)
                .ThenBy(e => e.Key, StringComparer.Ordinal)
                .ToList();
    }
}

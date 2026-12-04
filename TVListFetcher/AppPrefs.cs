using Android.Content;
using TVListFetcher.Core;

namespace TVListFetcher
{
    /// <summary>端末に保存する設定（アプリ専用。更新では引き継ぎ、アンインストールで消える）。</summary>
    public sealed class AppPrefs
    {
        private const string Name = "tvlf_settings";
        private const string KeyFavorites = "favorites";
        private const string KeyPlayerPackage = "player_package";
        private const string KeyPlayerActivity = "player_activity";
        private const string KeyPlayerLabel = "player_label";
        private const string KeyPlayerMime = "player_mime";
        private const string KeyPlayerUseUrl = "player_use_url";
        private const string KeyPassMode = "pass_mode";
        private const string KeyLastRow = "last_row";

        /// <summary>渡し方：保存したファイル（標準）。</summary>
        public const int PassFile = 0;
        /// <summary>渡し方：GitHub の URL をそのまま渡す。</summary>
        public const int PassUrl = 1;

        private readonly ISharedPreferences _sp;

        public AppPrefs(Context context)
        {
            _sp = context.GetSharedPreferences(Name, FileCreationMode.Private)!;
        }

        public Favorites LoadFavorites()
        {
            var raw = _sp.GetString(KeyFavorites, "");
            var f = Favorites.Deserialize(raw);
            // 以前の版（Free-TV の英語名：japan など）を新しいキー（国コード：jp など）に置き換える
            var migrated = Favorites.Deserialize(string.Join("\n", f.Keys.Select(UnifiedCatalog.MigrateKey)));
            if (migrated.Serialize() != f.Serialize()) SaveFavorites(migrated);
            return migrated;
        }

        public void SaveFavorites(Favorites f) =>
            _sp.Edit()!.PutString(KeyFavorites, f.Serialize())!.Apply();

        // ---- 「常時」で選んだプレイヤー ----
        public string? PlayerPackage => _sp.GetString(KeyPlayerPackage, null);
        public string? PlayerActivity => _sp.GetString(KeyPlayerActivity, null);
        public string? PlayerLabel => _sp.GetString(KeyPlayerLabel, null);
        public string? PlayerMime => _sp.GetString(KeyPlayerMime, null);
        public bool PlayerUseUrl => _sp.GetBoolean(KeyPlayerUseUrl, false);

        public void SavePlayer(PlayerCandidate p) =>
            _sp.Edit()!
               .PutString(KeyPlayerPackage, p.PackageName)!
               .PutString(KeyPlayerActivity, p.ActivityName)!
               .PutString(KeyPlayerLabel, p.Label)!
               .PutString(KeyPlayerMime, p.Mime)!
               .PutBoolean(KeyPlayerUseUrl, p.UseUrl)!
               .Apply();

        public void ClearPlayer() =>
            _sp.Edit()!
               .Remove(KeyPlayerPackage)!.Remove(KeyPlayerActivity)!.Remove(KeyPlayerLabel)!
               .Remove(KeyPlayerMime)!.Remove(KeyPlayerUseUrl)!
               .Apply();

        // ---- 前回選んでいた「国別／ジャンル」（country / music / news …） ----
        public string? LastMode
        {
            get => _sp.GetString("last_mode", null);
            set => _sp.Edit()!.PutString("last_mode", value)!.Apply();
        }

        // ---- 前回選んでいた行（あ行=0 … その他=10、未設定=-1） ----
        public int LastRow
        {
            get => _sp.GetInt(KeyLastRow, -1);
            set => _sp.Edit()!.PutInt(KeyLastRow, value)!.Apply();
        }

        // ---- 取得するサイト（オン・オフ） ----
        public bool IsSourceEnabled(SourceId s) => _sp.GetBoolean("source_" + (int)s, true);

        public void SetSourceEnabled(SourceId s, bool on) =>
            _sp.Edit()!.PutBoolean("source_" + (int)s, on)!.Apply();

        /// <summary>オン・オフの組み合わせ（変わったかどうかを調べるため）。</summary>
        public string SourcesSignature => string.Join(",", Sources.All.Select(s => IsSourceEnabled(s) ? "1" : "0"));

        // ---- 渡す前につながるか確かめる ----
        public bool CheckStreams
        {
            get => _sp.GetBoolean("check_streams", true);
            set => _sp.Edit()!.PutBoolean("check_streams", value)!.Apply();
        }

        // ---- つながるチャンネルが1つも無いとき：false＝プレイヤーへ渡す（標準）／true＝スキップする ----
        public bool SkipWhenNoneReachable
        {
            get => _sp.GetBoolean("skip_none_reachable", false);
            set => _sp.Edit()!.PutBoolean("skip_none_reachable", value)!.Apply();
        }

        // ---- 渡し方 ----
        public int PassMode
        {
            get => _sp.GetInt(KeyPassMode, PassFile);
            set => _sp.Edit()!.PutInt(KeyPassMode, value)!.Apply();
        }
    }
}

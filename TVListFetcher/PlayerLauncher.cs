using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Widget;
using TVListFetcher.Core;

namespace TVListFetcher
{
    /// <summary>プレイヤーの候補（インストール済みのアプリ）。</summary>
    public sealed class PlayerCandidate
    {
        public string PackageName { get; init; } = "";
        public string ActivityName { get; init; } = "";
        public string Label { get; init; } = "";
        public string Mime { get; init; } = FileShareProvider.PlaylistMime;
        /// <summary>保存ファイル（content://）を受け取れず、URL でだけ開けるプレイヤー。</summary>
        public bool UseUrl { get; init; }
    }

    /// <summary>
    /// プレイリストをプレイヤーに渡して起動する。
    /// 「常時」で選んだプレイヤーがあればそれで、無ければ選択画面（一回のみ／常時）を出す。
    /// </summary>
    public static class PlayerLauncher
    {
        private static readonly string[] Mimes =
        {
            FileShareProvider.PlaylistMime,       // audio/x-mpegurl
            "application/x-mpegurl",
            "application/vnd.apple.mpegurl",
        };

        private const string StickPlayerPrefix = "io.github.posn973.stickplayer";

        /// <summary>このプレイリストを開けるプレイヤーを集める（保存ファイルで開けるものを優先）。</summary>
        public static List<PlayerCandidate> FindPlayers(Context ctx, string key, string? directUrl)
        {
            var pm = ctx.PackageManager!;
            var own = ctx.PackageName;
            var result = new List<PlayerCandidate>();
            var seen = new HashSet<string>();

            void Collect(Android.Net.Uri data, bool useUrl)
            {
                foreach (var mime in Mimes)
                {
                    var probe = new Intent(Intent.ActionView);
                    probe.SetDataAndType(data, mime);
                    var list = pm.QueryIntentActivities(probe, (PackageInfoFlags)0x00010000 /* MATCH_DEFAULT_ONLY */);
                    if (list == null) continue;
                    foreach (var ri in list)
                    {
                        var ai = ri.ActivityInfo;
                        if (ai == null || ai.PackageName == null || ai.Name == null) continue;
                        if (ai.PackageName == own) continue;
                        if (!seen.Add(ai.PackageName)) continue; // 同じアプリは1回だけ
                        result.Add(new PlayerCandidate
                        {
                            PackageName = ai.PackageName,
                            ActivityName = ai.Name,
                            Label = ri.LoadLabel(pm) ?? ai.PackageName,
                            Mime = mime,
                            UseUrl = useUrl,
                        });
                    }
                }
            }

            Collect(FileShareProvider.PlaylistUri(key), useUrl: false);
            if (directUrl != null) Collect(Android.Net.Uri.Parse(directUrl)!, useUrl: true);

            // Stick Player を先頭に、あとは名前順
            return result
                .OrderBy(p => p.PackageName.StartsWith(StickPlayerPrefix, StringComparison.Ordinal) ? 0 : 1)
                .ThenBy(p => p.Label, StringComparer.CurrentCulture)
                .ToList();
        }

        /// <summary>プレイリストを再生する（必要ならプレイヤー選択画面を出す）。</summary>
        /// <param name="directUrl">URL で渡すときに使う、最初のサイトのプレイリストの URL（無ければ null）。</param>
        public static void Play(Activity activity, AppPrefs prefs, string key, string title, string? directUrl)
        {
            if (!string.IsNullOrEmpty(prefs.PlayerPackage) && !string.IsNullOrEmpty(prefs.PlayerActivity))
            {
                var saved = new PlayerCandidate
                {
                    PackageName = prefs.PlayerPackage!,
                    ActivityName = prefs.PlayerActivity!,
                    Label = prefs.PlayerLabel ?? prefs.PlayerPackage!,
                    Mime = prefs.PlayerMime ?? FileShareProvider.PlaylistMime,
                    UseUrl = prefs.PlayerUseUrl,
                };
                if (Launch(activity, saved, key, title, prefs.PassMode, directUrl)) return;

                // アンインストールされた等で起動できない → 設定を消して選び直し
                prefs.ClearPlayer();
                Toast.MakeText(activity, Lang.T($"「{saved.Label}」を起動できなかったため、プレイヤーを選び直してください", $"Could not start \"{saved.Label}\". Please choose a player again."), ToastLength.Long)!.Show();
            }

            var players = FindPlayers(activity, key, directUrl);
            if (players.Count == 0)
            {
                new AlertDialog.Builder(activity)
                    .SetTitle(Lang.T("プレイヤーが見つかりません", "No player found"))!
                    .SetMessage(Lang.T("このプレイリストを再生できるアプリがありません。\nStick Player などのプレイヤーをインストールしてください。", "No app can play this playlist.\nPlease install a player such as Stick Player."))!
                    .SetPositiveButton("OK", (s, e) => { })!
                    .Show();
                return;
            }

            ShowPicker(activity, prefs, players, key, title, directUrl);
        }

        private static void ShowPicker(Activity activity, AppPrefs prefs, List<PlayerCandidate> players, string key, string title, string? directUrl)
        {
            var labels = players.Select(p => p.UseUrl ? p.Label + Lang.T("（URLで渡す）", " (via URL)") : p.Label).ToArray();
            int selected = 0;

            new AlertDialog.Builder(activity)
                .SetTitle(Lang.T("再生するプレイヤーを選択", "Choose a player"))!
                .SetSingleChoiceItems(labels, 0, (s, e) => selected = e.Which)!
                .SetNeutralButton(Lang.T("一回のみ", "Just once"), (s, e) =>
                {
                    if (!Launch(activity, players[selected], key, title, prefs.PassMode, directUrl))
                        Toast.MakeText(activity, Lang.T("プレイヤーを起動できませんでした", "Could not start the player"), ToastLength.Long)!.Show();
                })!
                .SetPositiveButton(Lang.T("常時", "Always"), (s, e) =>
                {
                    var p = players[selected];
                    prefs.SavePlayer(p);
                    if (!Launch(activity, p, key, title, prefs.PassMode, directUrl))
                        Toast.MakeText(activity, Lang.T("プレイヤーを起動できませんでした", "Could not start the player"), ToastLength.Long)!.Show();
                })!
                .SetNegativeButton(Lang.T("キャンセル", "Cancel"), (s, e) => { })!
                .Show();
        }

        /// <summary>
        /// VLC 系（Stick Player・VLC）は、種類が audio で始まると動画の画面を開かずに裏で音声として再生してしまう。
        /// そのため VLC 系には「動画のプレイリスト」（video/x-mpegurl）として渡し、最初から動画の画面で開かせる。
        /// </summary>
        private const string VideoPlaylistMime = "video/x-mpegurl";

        private static bool IsVlcFamily(string packageName) =>
            packageName.StartsWith(StickPlayerPrefix, StringComparison.Ordinal) ||
            packageName.StartsWith("org.videolan.vlc", StringComparison.Ordinal);

        private static bool Launch(Activity activity, PlayerCandidate p, string key, string title, int passMode, string? directUrl)
        {
            var mime = IsVlcFamily(p.PackageName) ? VideoPlaylistMime : p.Mime;
            try
            {
                var intent = new Intent(Intent.ActionView);
                intent.SetClassName(p.PackageName, p.ActivityName);
                // URL で渡すのは「URL しか受け付けないプレイヤー」か「設定で URL を選んだ」とき（合わせたリストではなく最初のサイトの分）
                bool useUrl = directUrl != null && (p.UseUrl || passMode == AppPrefs.PassUrl);
                if (useUrl)
                {
                    intent.SetDataAndType(Android.Net.Uri.Parse(directUrl), mime);
                }
                else
                {
                    intent.SetDataAndType(FileShareProvider.PlaylistUri(key), mime);
                    intent.AddFlags(ActivityFlags.GrantReadUriPermission);
                }
                intent.PutExtra("title", title); // VLC 系はタイトルとして表示する
                activity.StartActivity(intent);
                return true;
            }
            catch (ActivityNotFoundException)
            {
                return false;
            }
            catch (Java.Lang.SecurityException)
            {
                return false;
            }
        }
    }
}

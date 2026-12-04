using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Widget;
using TVListFetcher.Core;

namespace TVListFetcher
{
    [Activity(
        Name = "io.github.posn973.tvlistfetcher.SettingsActivity",
        Label = "@string/title_settings",
        Theme = "@style/AppTheme",
        Exported = false,
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout
                             | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation)]
    public class SettingsActivity : Activity
    {
        private AppPrefs _prefs = null!;
        private TextView _txtPlayer = null!;
        private TextView _txtStore = null!;
        private Button _btnPassMode = null!;

        protected override void AttachBaseContext(Android.Content.Context? @base) =>
            base.AttachBaseContext(@base == null ? null : LocaleHelper.Wrap(@base));

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            SetContentView(Resource.Layout.activity_settings);
            _prefs = new AppPrefs(this);

            _txtPlayer = FindViewById<TextView>(Resource.Id.txtPlayer)!;
            _txtStore = FindViewById<TextView>(Resource.Id.txtStore)!;
            _btnPassMode = FindViewById<Button>(Resource.Id.btnPassMode)!;
            FindViewById<TextView>(Resource.Id.txtVersion)!.Text = Lang.T($"バージョン {Updater.CurrentVersion(this)}", $"Version {Updater.CurrentVersion(this)}");

            // 取得するサイトのオン・オフ（全部オフにはできない）
            BindSource(Resource.Id.chkFreeTv, SourceId.FreeTv);
            BindSource(Resource.Id.chkNexonic, SourceId.Nexonic);
            BindSource(Resource.Id.chkIptvOrg, SourceId.IptvOrg);

            var chkCheck = FindViewById<CheckBox>(Resource.Id.chkCheckStreams)!;
            chkCheck.Checked = _prefs.CheckStreams;
            chkCheck.CheckedChange += (s, e) =>
            {
                _prefs.CheckStreams = e.IsChecked;
                Refresh();
            };

            // つながるチャンネルが無いとき：押すたびに「渡す」⇔「スキップする」（確かめる設定がオンのときだけ使える）
            FindViewById<Button>(Resource.Id.btnNoneReachable)!.Click += (s, e) =>
            {
                _prefs.SkipWhenNoneReachable = !_prefs.SkipWhenNoneReachable;
                Refresh();
            };

            // 言語の切り替え：日本語のときは「English」、英語のときは「日本語」と表示し、押すと切り替える
            var btnLanguage = FindViewById<Button>(Resource.Id.btnLanguage)!;
            btnLanguage.Text = Lang.Ja ? "English" : "日本語";
            btnLanguage.Click += (s, e) =>
            {
                LocaleHelper.SetJapanese(this, !Lang.Ja);
                Recreate(); // この画面をすぐ新しい言語で作り直す（メイン画面は戻ったときに作り直す）
            };

            FindViewById<Button>(Resource.Id.btnClearPlayer)!.Click += (s, e) =>
            {
                _prefs.ClearPlayer();
                Toast.MakeText(this, Lang.T("プレイヤーをクリアしました。次の再生でプレイヤーを選び直せます", "Player cleared. You can choose a player again next time."), ToastLength.Long)!.Show();
                Refresh();
            };

            _btnPassMode.Click += (s, e) =>
            {
                _prefs.PassMode = _prefs.PassMode == AppPrefs.PassFile ? AppPrefs.PassUrl : AppPrefs.PassFile;
                Refresh();
            };

            FindViewById<Button>(Resource.Id.btnClearStore)!.Click += (s, e) =>
            {
                new AlertDialog.Builder(this)
                    .SetTitle(Lang.T("プレイリストのクリア", "Clear playlists"))!
                    .SetMessage(Lang.T("保存したプレイリストをすべて消します。\n（お気に入りとプレイヤーの設定は残ります）\nよろしいですか？", "Delete all saved playlists?\n(Favorites and the player setting are kept.)"))!
                    .SetPositiveButton(Lang.T("消す", "Delete"), (s2, e2) =>
                    {
                        new PlaylistStore(FilesDir!.AbsolutePath).ClearAll();
                        Toast.MakeText(this, Lang.T("保存したプレイリストを消しました", "Saved playlists deleted"), ToastLength.Short)!.Show();
                        Refresh();
                    })!
                    .SetNegativeButton(Lang.T("やめる", "Cancel"), (s2, e2) => { })!
                    .Show();
            };

            FindViewById<Button>(Resource.Id.btnUpdate)!.Click += async (s, e) => await Updater.CheckAsync(this, manual: true);

            Refresh();
        }

        private void BindSource(int id, SourceId src)
        {
            var chk = FindViewById<CheckBox>(id)!;
            chk.Text = $"{Sources.DisplayName(src)}　{Sources.Description(src)}";
            chk.Checked = _prefs.IsSourceEnabled(src);
            chk.CheckedChange += (s, e) =>
            {
                if (!e.IsChecked && Sources.All.Count(_prefs.IsSourceEnabled) <= 1)
                {
                    chk.Checked = true; // 最後の1つは外せない
                    Toast.MakeText(this, Lang.T("少なくとも1つのサイトをオンにしてください", "Please keep at least one site on"), ToastLength.Short)!.Show();
                    return;
                }
                _prefs.SetSourceEnabled(src, e.IsChecked);
            };
        }

        protected override void OnResume()
        {
            base.OnResume();
            Refresh();
        }

        private void Refresh()
        {
            var btnNone = FindViewById<Button>(Resource.Id.btnNoneReachable)!;
            btnNone.Text = _prefs.SkipWhenNoneReachable ? Lang.T("スキップする", "Skip") : Lang.T("渡す", "Play anyway");
            btnNone.Enabled = _prefs.CheckStreams;
            btnNone.Alpha = _prefs.CheckStreams ? 1f : 0.4f;   // 確かめない設定のときは使えないので薄く
            _txtPlayer.Text = string.IsNullOrEmpty(_prefs.PlayerPackage)
                ? Lang.T("いつも使うプレイヤー：未設定（再生のたびに選びます）", "Default player: not set (you choose each time)")
                : Lang.T($"いつも使うプレイヤー：{_prefs.PlayerLabel}", $"Default player: {_prefs.PlayerLabel}");
            _btnPassMode.Text = _prefs.PassMode == AppPrefs.PassFile
                ? Lang.T("渡し方：保存したファイル（標準）", "Pass as: saved file (default)")
                : Lang.T("渡し方：GitHub の URL", "Pass as: GitHub URL");
            var storeCount = new PlaylistStore(FilesDir!.AbsolutePath).Count;
            _txtStore.Text = Lang.T($"保存しているプレイリスト：{storeCount}件（最大{PlaylistStore.DefaultMaxCount}件）", $"Saved playlists: {storeCount} (up to {PlaylistStore.DefaultMaxCount})");
        }
    }
}

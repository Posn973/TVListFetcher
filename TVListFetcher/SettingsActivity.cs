using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Widget;
using TVListFetcher.Core;

namespace TVListFetcher
{
    [Activity(
        Name = "io.github.posn973.tvlistfetcher.SettingsActivity",
        Label = "設定",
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

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            SetContentView(Resource.Layout.activity_settings);
            _prefs = new AppPrefs(this);

            _txtPlayer = FindViewById<TextView>(Resource.Id.txtPlayer)!;
            _txtStore = FindViewById<TextView>(Resource.Id.txtStore)!;
            _btnPassMode = FindViewById<Button>(Resource.Id.btnPassMode)!;
            FindViewById<TextView>(Resource.Id.txtVersion)!.Text = $"バージョン {Updater.CurrentVersion(this)}";

            // 取得するサイトのオン・オフ（全部オフにはできない）
            BindSource(Resource.Id.chkFreeTv, SourceId.FreeTv);
            BindSource(Resource.Id.chkNexonic, SourceId.Nexonic);
            BindSource(Resource.Id.chkIptvOrg, SourceId.IptvOrg);

            var chkCheck = FindViewById<CheckBox>(Resource.Id.chkCheckStreams)!;
            chkCheck.Checked = _prefs.CheckStreams;
            chkCheck.CheckedChange += (s, e) => _prefs.CheckStreams = e.IsChecked;

            FindViewById<Button>(Resource.Id.btnClearPlayer)!.Click += (s, e) =>
            {
                _prefs.ClearPlayer();
                Toast.MakeText(this, "プレイヤーをクリアしました。次の再生でプレイヤーを選び直せます", ToastLength.Long)!.Show();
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
                    .SetTitle("プレイリストのクリア")!
                    .SetMessage("保存したプレイリストをすべて消します。\n（お気に入りとプレイヤーの設定は残ります）\nよろしいですか？")!
                    .SetPositiveButton("消す", (s2, e2) =>
                    {
                        new PlaylistStore(FilesDir!.AbsolutePath).ClearAll();
                        Toast.MakeText(this, "保存したプレイリストを消しました", ToastLength.Short)!.Show();
                        Refresh();
                    })!
                    .SetNegativeButton("やめる", (s2, e2) => { })!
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
                    Toast.MakeText(this, "少なくとも1つのサイトをオンにしてください", ToastLength.Short)!.Show();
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
            _txtPlayer.Text = string.IsNullOrEmpty(_prefs.PlayerPackage)
                ? "いつも使うプレイヤー：未設定（再生のたびに選びます）"
                : $"いつも使うプレイヤー：{_prefs.PlayerLabel}";
            _btnPassMode.Text = _prefs.PassMode == AppPrefs.PassFile
                ? "渡し方：保存したファイル（標準）"
                : "渡し方：GitHub の URL";
            _txtStore.Text = $"保存しているプレイリスト：{new PlaylistStore(FilesDir!.AbsolutePath).Count}件（最大{PlaylistStore.DefaultMaxCount}件）";
        }
    }
}

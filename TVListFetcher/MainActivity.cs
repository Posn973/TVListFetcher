using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using Android.Views;
using Android.Widget;
using TVListFetcher.Core;

namespace TVListFetcher
{
    [Activity(
        Name = "io.github.posn973.tvlistfetcher.MainActivity",
        Label = "TVList Fetcher",
        Theme = "@style/AppTheme",
        Exported = true,
        LaunchMode = LaunchMode.SingleTask,
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout
                             | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation)]
    [IntentFilter(new[] { Intent.ActionMain },
        Categories = new[] { Intent.CategoryLauncher, "android.intent.category.LEANBACK_LAUNCHER" })]
    public class MainActivity : Activity
    {
        private AppPrefs _prefs = null!;
        private Favorites _favorites = null!;
        private PlaylistStore _store = null!;
        // サイトごとの国の一覧（取得分 → 保存分 → 内蔵分）と、それを国ごとにまとめたもの
        private readonly Dictionary<SourceId, List<string>> _lists = new();
        private Dictionary<string, CountryEntry> _byKey = new();
        private List<CountryEntry> _countryEntries = new();   // 国別（五十音順）
        private string _sourcesSig = "";
        private List<CountryEntry> _all = new();              // いま右の一覧に出ているもの
        private List<CountryEntry> _favEntries = new();

        private ListView _listFav = null!;
        private ListView _listAll = null!;
        private TextView _txtStatus = null!;
        private TextView _txtFavEmpty = null!;
        private ArrayAdapter<string> _favAdapter = null!;
        private ArrayAdapter<string> _allAdapter = null!;
        private bool _busy;

        // ---- 画面の分け方 ----
        // Fire TV：3列（左：国別・ジャンル ／ 真ん中：あ行・か行… ／ 右：国）
        // スマホ　：上にタブ2段（1段目：国別・ジャンル ／ 2段目：あ行・か行…）
        private bool _isTv;
        private ListView _listModes = null!;
        private ArrayAdapter<string> _modesAdapter = null!;
        private LinearLayout _tabModes = null!;
        private ListView _listRows = null!;
        private ArrayAdapter<string> _rowsAdapter = null!;
        private LinearLayout _tabBar = null!;
        private TextView _txtAllHeader = null!;

        private const string CountryMode = "country";
        private static readonly string[] ModeIds = new[] { CountryMode }.Concat(GenreCatalog.All.Select(g => g.Id)).ToArray();
        private string _mode = CountryMode;

        private Dictionary<int, List<CountryEntry>> _groups = new();
        private List<int> _visibleRows = new();               // 1件以上ある行だけ
        private int _currentRow = -1;

        // ---- ジャンル（音楽・ニュースなど）の取得状態 ----
        private sealed class GenreState
        {
            public Dictionary<string, List<M3uItem>>? ByCountry;   // 国コード → チャンネル
            public DateTime LoadedAt = DateTime.MinValue;
            public bool Loading;
            public bool Failed;
            public string Note = "";
        }
        private readonly Dictionary<string, GenreState> _genreStates = new();
        private static readonly TimeSpan GenreFreshFor = TimeSpan.FromMinutes(10);

        private GenreState StateOf(Genre g)
        {
            if (!_genreStates.TryGetValue(g.Id, out var st)) _genreStates[g.Id] = st = new GenreState();
            return st;
        }

        private Genre? CurrentGenre => _mode == CountryMode ? null : GenreCatalog.Find(_mode);

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            SetContentView(Resource.Layout.activity_main);

            _prefs = new AppPrefs(this);
            _favorites = _prefs.LoadFavorites();
            _store = new PlaylistStore(FilesDir!.AbsolutePath);

            _listFav = FindViewById<ListView>(Resource.Id.listFav)!;
            _listAll = FindViewById<ListView>(Resource.Id.listAll)!;
            _txtStatus = FindViewById<TextView>(Resource.Id.txtStatus)!;
            _txtFavEmpty = FindViewById<TextView>(Resource.Id.txtFavEmpty)!;
            _txtAllHeader = FindViewById<TextView>(Resource.Id.txtAllHeader)!;

            _favAdapter = new ArrayAdapter<string>(this, Resource.Layout.list_item, new List<string>());
            _allAdapter = new ArrayAdapter<string>(this, Resource.Layout.list_item, new List<string>());
            _listFav.Adapter = _favAdapter;
            _listAll.Adapter = _allAdapter;

            // 国別・ジャンルと、あ行・か行…の切り替え（Fire TV は列、スマホはタブ）
            _isTv = DetectTv();
            _listModes = FindViewById<ListView>(Resource.Id.listModes)!;
            _listRows = FindViewById<ListView>(Resource.Id.listRows)!;
            _tabModes = FindViewById<LinearLayout>(Resource.Id.tabModes)!;
            _tabBar = FindViewById<LinearLayout>(Resource.Id.tabBar)!;
            _modesAdapter = new ArrayAdapter<string>(this, Resource.Layout.row_item, new List<string>());
            _rowsAdapter = new ArrayAdapter<string>(this, Resource.Layout.row_item, new List<string>());
            _listModes.Adapter = _modesAdapter;
            _listRows.Adapter = _rowsAdapter;
            var tvVis = _isTv ? ViewStates.Visible : ViewStates.Gone;
            var phoneVis = _isTv ? ViewStates.Gone : ViewStates.Visible;
            _listModes.Visibility = tvVis;
            _listRows.Visibility = tvVis;
            FindViewById<View>(Resource.Id.scrollModeTabs)!.Visibility = phoneVis;
            FindViewById<View>(Resource.Id.scrollTabs)!.Visibility = phoneVis;

            // リモコンで上下に動かすだけで右側が切り替わる。決定ボタンで右の列へ移る
            _listModes.ItemSelected += (s, e) => { if (e.Position >= 0 && e.Position < ModeIds.Length) SelectMode(ModeIds[e.Position]); };
            _listModes.ItemClick += (s, e) =>
            {
                if (e.Position < ModeIds.Length) SelectMode(ModeIds[e.Position]);
                _listRows.RequestFocus();
            };
            _listRows.ItemSelected += (s, e) => { if (e.Position >= 0 && e.Position < _visibleRows.Count) SelectRow(_visibleRows[e.Position]); };
            _listRows.ItemClick += (s, e) =>
            {
                if (e.Position < _visibleRows.Count) SelectRow(_visibleRows[e.Position]);
                _listAll.RequestFocus();
            };

            // 前回の選択（国別・ジャンル と 行）
            var lastMode = _prefs.LastMode;
            _mode = ModeIds.Contains(lastMode) ? lastMode! : CountryMode;
            _currentRow = _prefs.LastRow;

            _listFav.ItemClick += (s, e) => { if (e.Position < _favEntries.Count) _ = FetchAndPlayAsync(_favEntries[e.Position]); };
            _listAll.ItemClick += (s, e) => { if (e.Position < _all.Count) _ = FetchAndPlayAsync(_all[e.Position]); };
            _listFav.ItemLongClick += (s, e) => { if (e.Position < _favEntries.Count) ToggleFavorite(_favEntries[e.Position]); e.Handled = true; };
            _listAll.ItemLongClick += (s, e) => { if (e.Position < _all.Count) ToggleFavorite(_all[e.Position]); e.Handled = true; };

            FindViewById<Button>(Resource.Id.btnRefresh)!.Click += (s, e) =>
            {
                _ = RefreshCatalogAsync(manual: true);
                if (CurrentGenre is { } g)
                {
                    StateOf(g).LoadedAt = DateTime.MinValue;
                    _ = LoadGenreAsync(g);
                }
            };
            FindViewById<Button>(Resource.Id.btnSettings)!.Click += (s, e) => StartActivity(new Intent(this, typeof(SettingsActivity)));

            RenderModeSelector();

            // まず保存してある一覧（無ければ内蔵の一覧）を表示し、裏で GitHub から最新の一覧を取る
            foreach (var src in Sources.All) _lists[src] = Sources.LoadOrBuiltIn(FilesDir!.AbsolutePath, src);
            _txtStatus.Text = "保存済みの一覧を表示しています";
            Render();

            _ = RefreshCatalogAsync(manual: false);
            if (!Updater.CheckedThisRun) _ = Updater.CheckAsync(this, manual: false);
        }

        // ---------------- 表示 ----------------

        /// <summary>国別の一覧とお気に入りを作り直し、画面全体を更新する。</summary>
        private void Render()
        {
            // オンにしているサイトの一覧だけを、国ごとに1件にまとめる
            _sourcesSig = _prefs.SourcesSignature;
            List<string>? ListIf(SourceId src) => _prefs.IsSourceEnabled(src) ? _lists[src] : null;
            var entries = UnifiedCatalog.Build(ListIf(SourceId.FreeTv), ListIf(SourceId.Nexonic), ListIf(SourceId.IptvOrg));
            _byKey = entries.ToDictionary(e => e.Key);
            _countryEntries = CountryNames.SortEntries(entries);

            _favEntries = _favorites.Keys.Select(DescribeFavorite).ToList();

            // Clear/Add で中身だけ入れ替える（リモコンのカーソル位置をなるべく保つため）
            _favAdapter.SetNotifyOnChange(false);
            _favAdapter.Clear();
            foreach (var e in _favEntries) _favAdapter.Add("★ " + e.Display);
            _favAdapter.NotifyDataSetChanged();

            _txtFavEmpty.Visibility = _favEntries.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
            _listFav.Visibility = _favEntries.Count == 0 ? ViewStates.Gone : ViewStates.Visible;

            RebuildView();
        }

        /// <summary>いまの「国別／ジャンル」に合わせて、行（あ行…）と右の一覧を作り直す。</summary>
        private void RebuildView()
        {
            List<CountryEntry> entries;
            if (CurrentGenre is { } g)
            {
                var st = StateOf(g);
                if (!st.Loading && (st.ByCountry == null || DateTime.UtcNow - st.LoadedAt > GenreFreshFor)) _ = LoadGenreAsync(g);
                entries = st.ByCountry == null ? new List<CountryEntry>() : CountryNames.SortEntries(GenreCatalog.Entries(g, st.ByCountry));
            }
            else
            {
                entries = _countryEntries;
            }

            _groups = entries.GroupBy(CountryNames.RowOf).ToDictionary(x => x.Key, x => x.ToList());
            _visibleRows = _groups.Keys.OrderBy(k => k).ToList(); // 0件の行は出さない
            if (!_visibleRows.Contains(_currentRow))
                _currentRow = _visibleRows.Count > 0 ? _visibleRows[0] : -1;

            RenderRowSelector();
            RenderCountryList();
        }

        // ---- 国別・ジャンルの選択（左の列／1段目のタブ） ----

        private static string ModeLabel(string id) =>
            id == CountryMode ? "◎ 国別" : GenreCatalog.Find(id)?.Label ?? id;

        private void RenderModeSelector()
        {
            if (_isTv)
            {
                _modesAdapter.SetNotifyOnChange(false);
                _modesAdapter.Clear();
                foreach (var id in ModeIds) _modesAdapter.Add(ModeLabel(id));
                _modesAdapter.NotifyDataSetChanged();
            }
            else
            {
                _tabModes.RemoveAllViews();
                foreach (var id in ModeIds)
                {
                    var mode = id;
                    AddTab(_tabModes, ModeLabel(id), new Java.Lang.String(id), () => SelectMode(mode));
                }
            }
            MarkCurrentMode();
        }

        private void MarkCurrentMode()
        {
            if (_isTv)
            {
                int pos = Array.IndexOf(ModeIds, _mode);
                if (pos >= 0)
                {
                    _listModes.SetItemChecked(pos, true);
                    if (_listModes.SelectedItemPosition != pos) _listModes.SetSelection(pos);
                }
            }
            else
            {
                for (int i = 0; i < _tabModes.ChildCount; i++)
                {
                    var v = _tabModes.GetChildAt(i)!;
                    v.Selected = v.Tag?.ToString() == _mode;
                }
            }
        }

        private void SelectMode(string mode)
        {
            if (mode == _mode) return;
            _mode = mode;
            _prefs.LastMode = mode;
            MarkCurrentMode();
            RebuildView();
            _listAll.SetSelection(0);
        }

        // ---- 行の選択（真ん中の列／2段目のタブ） ----

        private void RenderRowSelector()
        {
            if (_isTv)
            {
                _rowsAdapter.SetNotifyOnChange(false);
                _rowsAdapter.Clear();
                foreach (var r in _visibleRows) _rowsAdapter.Add($"{CountryNames.RowLabels[r]}（{_groups[r].Count}）");
                _rowsAdapter.NotifyDataSetChanged();
            }
            else
            {
                _tabBar.RemoveAllViews();
                foreach (var r in _visibleRows)
                {
                    var row = r;
                    AddTab(_tabBar, CountryNames.RowLabels[r], new Java.Lang.Integer(r), () => SelectRow(row));
                }
            }
            MarkCurrentRow();
        }

        /// <summary>スマホのタブを1つ足す。</summary>
        private void AddTab(LinearLayout bar, string text, Java.Lang.Object tag, Action onClick)
        {
            int dp(int v) => (int)(v * Resources!.DisplayMetrics!.Density);
            var tab = new TextView(this)
            {
                Text = text,
                TextSize = 16,
                Clickable = true,
                Focusable = true,
                Tag = tag,
            };
            tab.SetTextColor(Resources!.GetColorStateList(Resource.Color.text_tab, Theme)); // カーソル時は黒
            tab.SetPadding(dp(14), dp(8), dp(14), dp(8));
            tab.SetBackgroundResource(Resource.Drawable.tab_bg);
            tab.Click += (s, e) => onClick();
            var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
            lp.SetMargins(0, 0, dp(6), dp(4));
            bar.AddView(tab, lp);
        }

        /// <summary>今の行に色を付ける。</summary>
        private void MarkCurrentRow()
        {
            if (_isTv)
            {
                int pos = _visibleRows.IndexOf(_currentRow);
                if (pos >= 0)
                {
                    _listRows.SetItemChecked(pos, true);
                    // 選択位置も合わせる（合わせないと最初の表示で「あ行」に戻ってしまう）
                    if (_listRows.SelectedItemPosition != pos) _listRows.SetSelection(pos);
                }
            }
            else
            {
                for (int i = 0; i < _tabBar.ChildCount; i++)
                {
                    var v = _tabBar.GetChildAt(i)!;
                    v.Selected = v.Tag is Java.Lang.Integer t && t.IntValue() == _currentRow;
                }
            }
        }

        /// <summary>行を切り替える（前回の行として覚えておく）。</summary>
        private void SelectRow(int row)
        {
            if (row == _currentRow) return;
            _currentRow = row;
            _prefs.LastRow = row;
            MarkCurrentRow();
            RenderCountryList();
            _listAll.SetSelection(0);
        }

        /// <summary>右（スマホは下）の一覧を、今の行の分で作り直す。</summary>
        private void RenderCountryList()
        {
            _all = _currentRow >= 0 && _groups.TryGetValue(_currentRow, out var list) ? list : new List<CountryEntry>();

            _allAdapter.SetNotifyOnChange(false);
            _allAdapter.Clear();
            foreach (var e in _all)
            {
                var name = e.Display;
                // 国別の「その他」の行では先頭の「その他 ＞ 」を省く
                var prefix = "その他" + CountryNames.Separator;
                if (_currentRow == CountryNames.OtherRow && name.StartsWith(prefix, StringComparison.Ordinal))
                    name = name.Substring(prefix.Length);
                _allAdapter.Add((_favorites.Contains(e.Key) ? "★ " : "　 ") + name);
            }
            _allAdapter.NotifyDataSetChanged();

            var label = _currentRow >= 0 ? CountryNames.RowLabels[_currentRow] : "";
            var hint = _isTv ? "長押し／メニューボタンでお気に入り登録・解除" : "長押しでお気に入り登録・解除";
            if (CurrentGenre is { } g)
            {
                var st = StateOf(g);
                if (st.ByCountry == null)
                    _txtAllHeader.Text = st.Failed && !st.Loading
                        ? $"{g.Label} ― 取得できませんでした（「一覧を更新」でやり直せます）"
                        : $"{g.Label} ― 世界の{g.Title}チャンネルを取得しています…";
                else
                    _txtAllHeader.Text = $"{g.Label} ― {label}（{_all.Count}か国）　国を選ぶとその国のチャンネルを再生　{hint}{st.Note}";
            }
            else
            {
                _txtAllHeader.Text = $"すべての国・地域 ― {label}（{_all.Count}件）　{hint}";
            }
        }

        /// <summary>お気に入りの表示（ジャンルの国は「♪ 音楽 ＞ 日本」）。</summary>
        private CountryEntry DescribeFavorite(string key)
        {
            if (GenreCatalog.ParseKey(key) is { } gk)
                return new CountryEntry { Key = key, Display = $"{gk.Genre.Label}{CountryNames.Separator}{GenreCatalog.CountryName(gk.Code)}" };
            return _byKey.TryGetValue(key, out var fe) ? fe : UnifiedCatalog.DescribeKey(key);
        }

        // ---------------- ジャンル（音楽・ニュース・スポーツ・アニメ/キッズ・映画・天気） ----------------

        /// <summary>3サイトのジャンル別プレイリストを取得して国ごとに分ける。取れなければ前回の分を使う。</summary>
        private async Task LoadGenreAsync(Genre g)
        {
            var st = StateOf(g);
            if (st.Loading) return;
            st.Loading = true;
            if (_mode == g.Id) RenderCountryList();
            try
            {
                var (items, failed) = await GenreCatalog.FetchAsync(AppHttp.Http(Updater.CurrentVersion(this)), g, _prefs.IsSourceEnabled);
                GenreCatalog.SaveCache(FilesDir!.AbsolutePath, g, items);
                st.ByCountry = GenreCatalog.GroupByCountry(items);
                st.Failed = false;
                st.Note = failed.Count > 0 ? $"　※{string.Join("・", failed)} は取得できませんでした" : "";
            }
            catch (Exception)
            {
                if (st.ByCountry == null)
                {
                    var cached = GenreCatalog.LoadCache(FilesDir!.AbsolutePath, g);
                    if (cached != null)
                    {
                        st.ByCountry = GenreCatalog.GroupByCountry(cached);
                        st.Note = "　※取得できなかったため、前回の一覧を表示しています";
                    }
                    else st.Failed = true;
                }
            }
            finally
            {
                st.LoadedAt = DateTime.UtcNow; // 失敗してもすぐには取り直さない
                st.Loading = false;
            }
            if (_mode == g.Id) RebuildView();
        }

        /// <summary>ジャンルの国を選んだとき：その国のチャンネルだけを確かめて渡す。</summary>
        private async Task FetchAndPlayGenreAsync(CountryEntry entry)
        {
            if (GenreCatalog.ParseKey(entry.Key) is not { } gk) return;
            if (_busy) return;
            _busy = true;
            var (g, code) = gk;
            var title = $"{g.Title}{CountryNames.Separator}{GenreCatalog.CountryName(code)}";

            var dialog = new AlertDialog.Builder(this)
                .SetMessage($"「{title}」のチャンネルを用意しています…")!
                .SetCancelable(false)!
                .Create()!;
            dialog.Show();

            try
            {
                // お気に入りから直接選んだときなど、一覧がまだ無い・古いときは取り直す
                var st = StateOf(g);
                if (st.ByCountry == null || DateTime.UtcNow - st.LoadedAt > GenreFreshFor)
                {
                    dialog.SetMessage($"世界の{g.Title}チャンネルの一覧を取得しています…");
                    st.LoadedAt = DateTime.MinValue;
                    await LoadGenreAsync(g);
                }

                if (st.ByCountry == null || !st.ByCountry.TryGetValue(code, out var items) || items.Count == 0)
                    throw new InvalidOperationException($"この国の{g.Title}チャンネルは見つかりませんでした");

                int deadCount = 0;
                if (_prefs.CheckStreams)
                {
                    var http = AppHttp.Http(Updater.CurrentVersion(this));
                    var dead = await StreamChecker.FindDeadAsync(http, items, (done, total) =>
                        RunOnUiThread(() => dialog.SetMessage($"「{title}」のチャンネルがつながるか確認しています… {done}/{total}")));
                    deadCount = dead.Count;
                    items = PlaylistMerger.DeadToEnd(items, dead);
                }

                var bytes = System.Text.Encoding.UTF8.GetBytes(PlaylistMerger.Build(items));
                _store.SaveIfChanged(entry.Key, bytes, Now());
                dialog.Dismiss();

                var msg = $"{items.Count}チャンネル";
                if (_prefs.CheckStreams) msg += deadCount > 0 ? $"（つながらない{deadCount}件は末尾）" : "（すべてつながりました）";
                Toast.MakeText(this, msg, ToastLength.Long)!.Show();

                _store.MarkPlayed(entry.Key, Now());
                _store.Trim(PlaylistStore.DefaultMaxCount);
                PlayerLauncher.Play(this, _prefs, entry.Key, title, null);
            }
            catch (Exception ex)
            {
                dialog.Dismiss();
                if (_store.Has(entry.Key))
                {
                    new AlertDialog.Builder(this)
                        .SetTitle("取得できませんでした")!
                        .SetMessage("取得できませんでした。保存済みのリストで再生しますか？")!
                        .SetPositiveButton("再生する", (s, e) =>
                        {
                            _store.MarkPlayed(entry.Key, Now());
                            PlayerLauncher.Play(this, _prefs, entry.Key, title, null);
                        })!
                        .SetNegativeButton("やめる", (s, e) => { })!
                        .Show();
                }
                else
                {
                    var reason = ex is InvalidOperationException ? ex.Message : "ネットワークの接続を確認してください。";
                    Updater.ShowMessage(this, "取得できませんでした", $"「{title}」を用意できませんでした。\n{reason}");
                }
            }
            finally
            {
                _busy = false;
            }
        }

        /// <summary>Fire TV（テレビ）で動いているか。</summary>
        private bool DetectTv()
        {
            var ui = (UiModeManager?)GetSystemService(UiModeService);
            if (ui != null && ui.CurrentModeType == UiMode.TypeTelevision) return true;
            var pm = PackageManager!;
            return pm.HasSystemFeature("amazon.hardware.fire_tv") || pm.HasSystemFeature("android.software.leanback");
        }

        // ---------------- お気に入り ----------------

        private void ToggleFavorite(CountryEntry entry)
        {
            bool added = _favorites.Toggle(entry.Key);
            _prefs.SaveFavorites(_favorites);
            Render();
            Toast.MakeText(this, added ? $"「{entry.Display}」をお気に入りに登録しました" : $"「{entry.Display}」をお気に入りから外しました",
                ToastLength.Short)!.Show();
        }

        /// <summary>リモコンのメニューボタンで、選んでいる国のお気に入りを登録・解除する。</summary>
        public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
        {
            if (keyCode == Keycode.Menu)
            {
                var focused = CurrentFocus;
                if (focused == _listAll && _listAll.SelectedItemPosition >= 0 && _listAll.SelectedItemPosition < _all.Count)
                {
                    ToggleFavorite(_all[_listAll.SelectedItemPosition]);
                    return true;
                }
                if (focused == _listFav && _listFav.SelectedItemPosition >= 0 && _listFav.SelectedItemPosition < _favEntries.Count)
                {
                    ToggleFavorite(_favEntries[_listFav.SelectedItemPosition]);
                    return true;
                }
            }
            return base.OnKeyDown(keyCode, e);
        }

        /// <summary>設定でサイトのオン・オフを変えて戻ってきたら、一覧を作り直す。</summary>
        protected override void OnResume()
        {
            base.OnResume();
            if (_sourcesSig.Length > 0 && _sourcesSig != _prefs.SourcesSignature)
            {
                _genreStates.Clear(); // サイトが変わったのでジャンルも取り直す
                Render();
                _ = RefreshCatalogAsync(manual: false);
            }
        }

        // ---------------- 国の一覧の取得（オンにしているサイトから同時に） ----------------

        private async Task RefreshCatalogAsync(bool manual)
        {
            _txtStatus.Text = "国の一覧を取得しています…";
            var http = AppHttp.Http(Updater.CurrentVersion(this));
            var enabled = Sources.All.Where(_prefs.IsSourceEnabled).ToList();
            var failed = new List<string>();

            var tasks = enabled.Select(async src =>
            {
                try
                {
                    var keys = await Sources.FetchListAsync(http, src);
                    Sources.SaveCache(FilesDir!.AbsolutePath, src, keys);
                    return (src, keys: (List<string>?)keys);
                }
                catch (Exception)
                {
                    return (src, keys: (List<string>?)null);
                }
            }).ToList();

            foreach (var (src, keys) in await Task.WhenAll(tasks))
            {
                if (keys != null) _lists[src] = keys;
                else failed.Add(Sources.DisplayName(src));
            }

            Render();
            int count = _countryEntries.Count;
            _txtStatus.Text = failed.Count == 0
                ? $"国の一覧を更新しました（{count}か国・地域）"
                : $"国の一覧を更新しました（{count}か国・地域）　※{string.Join("・", failed)} は取得できず、保存済みの一覧を使っています";
            if (manual && failed.Count > 0)
                Toast.MakeText(this, $"{string.Join("・", failed)} から国の一覧を取得できませんでした", ToastLength.Long)!.Show();
        }

        // ---------------- プレイリストの取得と再生 ----------------

        private async Task FetchAndPlayAsync(CountryEntry entry)
        {
            if (GenreCatalog.IsGenreKey(entry.Key))
            {
                await FetchAndPlayGenreAsync(entry);
                return;
            }
            if (_busy) return;
            _busy = true;

            var dialog = new AlertDialog.Builder(this)
                .SetMessage($"「{entry.Display}」のプレイリストを取得しています…")!
                .SetCancelable(false)!
                .Create()!;
            dialog.Show();

            try
            {
                var urls = UnifiedCatalog.SourceUrls(entry, _prefs.IsSourceEnabled);
                if (urls.Count == 0) throw new InvalidOperationException("オンにしているサイトにこの国はありません");

                // 1) オンにしているサイトから同時に取得
                var http = AppHttp.Http(Updater.CurrentVersion(this));
                var results = await Task.WhenAll(urls.Select(async u =>
                {
                    try
                    {
                        var data = await http.GetByteArrayAsync(u.Url);
                        return LooksLikeM3u(data) ? (u.Source, Items: PlaylistMerger.Parse(Utf8(data))) : (u.Source, Items: (List<M3uItem>?)null);
                    }
                    catch (Exception)
                    {
                        return (u.Source, Items: (List<M3uItem>?)null);
                    }
                }));

                var failed = results.Where(r => r.Items == null).Select(r => Sources.DisplayName(r.Source)).Distinct().ToList();
                var ok = results.Where(r => r.Items != null).Select(r => r.Items!).ToList(); // 優先順のまま
                if (ok.Count == 0) throw new InvalidDataException("どのサイトからも取得できませんでした");

                // 2) 1本にまとめる（同じ URL は1つだけ）
                var merged = PlaylistMerger.Merge(ok);
                if (merged.Count == 0) throw new InvalidDataException("チャンネルがありませんでした");

                // 3) つながるか確かめて、つながらないものを末尾へ
                int deadCount = 0;
                if (_prefs.CheckStreams)
                {
                    dialog.SetMessage($"「{entry.Display}」のチャンネルがつながるか確認しています…");
                    var dead = await StreamChecker.FindDeadAsync(http, merged, (done, total) =>
                        RunOnUiThread(() => dialog.SetMessage($"「{entry.Display}」のチャンネルがつながるか確認しています… {done}/{total}")));
                    deadCount = dead.Count;
                    merged = PlaylistMerger.DeadToEnd(merged, dead);
                }

                var bytes = System.Text.Encoding.UTF8.GetBytes(PlaylistMerger.Build(merged));
                _store.SaveIfChanged(entry.Key, bytes, Now());
                dialog.Dismiss();

                var msg = $"{merged.Count}チャンネル";
                if (_prefs.CheckStreams) msg += deadCount > 0 ? $"（つながらない{deadCount}件は末尾）" : "（すべてつながりました）";
                if (failed.Count > 0) msg += $"\n{string.Join("・", failed)} からは取得できませんでした";
                Toast.MakeText(this, msg, ToastLength.Long)!.Show();
                PlayStored(entry);
            }
            catch (Exception ex)
            {
                dialog.Dismiss();
                if (_store.Has(entry.Key))
                {
                    new AlertDialog.Builder(this)
                        .SetTitle("取得できませんでした")!
                        .SetMessage("取得できませんでした。保存済みのリストで再生しますか？")!
                        .SetPositiveButton("再生する", (s, e) => PlayStored(entry))!
                        .SetNegativeButton("やめる", (s, e) => { })!
                        .Show();
                }
                else
                {
                    var reason = ex is InvalidOperationException ? ex.Message : "ネットワークの接続を確認してください。";
                    Updater.ShowMessage(this, "取得できませんでした",
                        $"「{entry.Display}」のプレイリストを取得できませんでした。\n{reason}");
                }
            }
            finally
            {
                _busy = false;
            }
        }

        private void PlayStored(CountryEntry entry)
        {
            _store.MarkPlayed(entry.Key, Now());
            _store.Trim(PlaylistStore.DefaultMaxCount); // 10件を超えたら「最後に再生した日」が古いものから消す
            // 「URL で渡す」設定やURLしか受け付けないプレイヤー用に、最初のサイトの URL も渡しておく
            var first = UnifiedCatalog.SourceUrls(entry, _prefs.IsSourceEnabled).Select(u => u.Url).FirstOrDefault();
            PlayerLauncher.Play(this, _prefs, entry.Key, entry.Display, first);
        }

        private static bool LooksLikeM3u(byte[] data)
        {
            int start = data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF ? 3 : 0; // BOM
            var head = System.Text.Encoding.UTF8.GetString(data, start, Math.Min(16, data.Length - start)).TrimStart();
            return head.StartsWith("#EXTM3U", StringComparison.Ordinal);
        }

        private static string Utf8(byte[] data) =>
            System.Text.Encoding.UTF8.GetString(data).TrimStart('\uFEFF');

        private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }
}

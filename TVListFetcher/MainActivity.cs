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
        private TopicCatalog.State _topics = new();
        private bool _refreshing;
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
        // 画面ではなくアプリ全体で持つ（言語の切り替えで画面を作り直しても、取り直さずにすぐ表示できる）。
        // 中身は国コードで持ち、言語に関係しない。表示名は表示するときに今の言語で作る。
        private sealed class GenreState
        {
            public Dictionary<string, List<M3uItem>>? ByCountry;   // 国コード → チャンネル
            public DateTime LoadedAt = DateTime.MinValue;
            public bool Loading;
            public bool Failed;
            public Task? LoadTask;                                 // 取得中の処理（重ならないよう、取得中ならこれを待つ）
            public List<string> FailedSites = new();               // 取得できなかったサイト
            public bool UsedCache;                                 // 前回保存した一覧を使っている
        }
        private static readonly Dictionary<string, GenreState> s_genreStates = new();
        private static readonly TimeSpan GenreFreshFor = TimeSpan.FromMinutes(10);

        /// <summary>ジャンルの取得状態（オンにしているサイトの組み合わせごと）。</summary>
        private GenreState StateOf(Genre g)
        {
            var key = _prefs.SourcesSignature + "|" + g.Id;
            if (!s_genreStates.TryGetValue(key, out var st)) s_genreStates[key] = st = new GenreState();
            return st;
        }

        /// <summary>見出しの後ろに付ける注意書き（今の言語で作る）。</summary>
        private static string NoteOf(GenreState st)
        {
            if (st.UsedCache)
                return Lang.T("　※取得できなかったため、前回の一覧を表示しています", "   * Could not get the latest list; showing the previous one");
            if (st.FailedSites.Count > 0)
                return Lang.T($"　※{string.Join("・", st.FailedSites)} は取得できませんでした", $"   * Could not get from {string.Join(", ", st.FailedSites)}");
            return "";
        }

        private Genre? CurrentGenre => _mode == CountryMode ? null : GenreCatalog.Find(_mode);

        private bool _createdJa;   // この画面を作ったときの言語（設定で変わったら作り直す）

        /// <summary>表示言語（設定で選んだ言語、無ければ端末の言語）で画面を作る。</summary>
        protected override void AttachBaseContext(Context? @base) =>
            base.AttachBaseContext(@base == null ? null : LocaleHelper.Wrap(@base));

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            _createdJa = Lang.Ja;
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
            _topics = TopicCatalog.Load(FilesDir!.AbsolutePath);
            _txtStatus.Text = Lang.T("保存済みの一覧を表示しています", "Showing the saved list");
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
            var entries = UnifiedCatalog.Build(ListIf(SourceId.FreeTv), ListIf(SourceId.Nexonic), ListIf(SourceId.IptvOrg),
                _prefs.IsSourceEnabled(SourceId.GitHubTopics) ? _topics.Countries : null);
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
                // 取得中（前の画面が始めた分も含む）なら、その終わりを待って表示し直す。
                // まだ無い・古いときは取得する。失敗したときは、すぐに取り直し続けないよう10分待つ（「一覧を更新」ですぐやり直せる）
                bool stale = DateTime.UtcNow - st.LoadedAt > GenreFreshFor;
                if (st.Loading || (st.ByCountry == null && !st.Failed) || stale) _ = LoadGenreAsync(g);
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
            id == CountryMode ? Lang.T("◎ 国別", "◎ Countries") : GenreCatalog.Find(id)?.Label ?? id;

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
                var prefix = CountryNames.OtherName + CountryNames.Separator;
                if (_currentRow == CountryNames.OtherRow && name.StartsWith(prefix, StringComparison.Ordinal))
                    name = name.Substring(prefix.Length);
                _allAdapter.Add((_favorites.Contains(e.Key) ? "★ " : "　 ") + name);
            }
            _allAdapter.NotifyDataSetChanged();

            var label = _currentRow >= 0 ? CountryNames.RowLabels[_currentRow] : "";
            var hint = _isTv
                ? Lang.T("長押し／メニューボタンでお気に入り登録・解除", "Long-press / Menu button: add or remove favorite")
                : Lang.T("長押しでお気に入り登録・解除", "Long-press: add or remove favorite");
            if (CurrentGenre is { } g)
            {
                var st = StateOf(g);
                if (st.ByCountry == null)
                    _txtAllHeader.Text = st.Failed && !st.Loading
                        ? Lang.T($"{g.Label} ― 取得できませんでした（「一覧を更新」でやり直せます）", $"{g.Label} ― Could not get the list (press \"Refresh\" to try again)")
                        : Lang.T($"{g.Label} ― 世界の{g.Title}チャンネルを取得しています…", $"{g.Label} ― Getting {g.Title} channels from around the world…");
                else
                    _txtAllHeader.Text = Lang.T($"{g.Label} ― {label}（{_all.Count}か国）　国を選ぶとその国のチャンネルを再生　{hint}{NoteOf(st)}",
                                                 $"{g.Label} ― {label} ({_all.Count} countries)   Select a country to play its channels   {hint}{NoteOf(st)}");
            }
            else
            {
                _txtAllHeader.Text = Lang.T($"すべての国・地域 ― {label}（{_all.Count}件）　{hint}", $"All countries ― {label} ({_all.Count})   {hint}");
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
            // すでに取得中なら新しく始めず、その結果を待つ（同じ保存ファイルへの書き込みが重ならないように）
            if (st.LoadTask == null || st.LoadTask.IsCompleted)
                st.LoadTask = FetchGenreAsync(g, st, FilesDir!.AbsolutePath,
                                              AppHttp.Http(Updater.CurrentVersion(this)), _prefs.IsSourceEnabled);

            if (!IsDestroyed && _mode == g.Id) RenderCountryList();   // 「取得しています…」を表示
            try { await st.LoadTask; } catch (Exception) { }

            // 取得が終わったら（成功・失敗にかかわらず）必ず表示し直す。この画面が閉じられていたら何もしない
            if (IsFinishing || IsDestroyed || _mode != g.Id) return;
            try { RebuildView(); } catch (Exception) { }
        }

        /// <summary>実際の取得（画面に依存しない）。どんなエラーでも状態を必ず「取得済み」か「失敗」にして終える。</summary>
        private static async Task FetchGenreAsync(Genre g, GenreState st, string filesDir, HttpClient http, Func<SourceId, bool> enabled)
        {
            st.Loading = true;
            try
            {
                var (items, failed) = await GenreCatalog.FetchAsync(http, g, enabled);
                try { GenreCatalog.SaveCache(filesDir, g, items); } catch (Exception) { /* 保存できなくても表示は続ける */ }
                st.ByCountry = GenreCatalog.GroupByCountry(items);
                st.Failed = false;
                st.UsedCache = false;
                st.FailedSites = failed;
            }
            catch (Exception)
            {
                if (st.ByCountry == null)
                {
                    List<M3uItem>? cached = null;
                    try { cached = GenreCatalog.LoadCache(filesDir, g); } catch (Exception) { }
                    if (cached != null)
                    {
                        st.ByCountry = GenreCatalog.GroupByCountry(cached);
                        st.UsedCache = true;
                    }
                    else st.Failed = true;
                }
            }
            finally
            {
                st.LoadedAt = DateTime.UtcNow; // 失敗してもすぐには取り直さない
                st.Loading = false;
            }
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
                .SetMessage(Lang.T($"「{title}」のチャンネルを用意しています…", $"Preparing \"{title}\" channels…"))!
                .SetCancelable(false)!
                .Create()!;
            dialog.Show();

            try
            {
                // お気に入りから直接選んだときなど、一覧がまだ無い・古いときは取り直す
                var st = StateOf(g);
                if (st.ByCountry == null || DateTime.UtcNow - st.LoadedAt > GenreFreshFor)
                {
                    dialog.SetMessage(Lang.T($"世界の{g.Title}チャンネルの一覧を取得しています…", $"Getting the list of {g.Title} channels from around the world…"));
                    st.LoadedAt = DateTime.MinValue;
                    await LoadGenreAsync(g);
                }

                if (st.ByCountry == null || !st.ByCountry.TryGetValue(code, out var items) || items.Count == 0)
                    throw new InvalidOperationException(Lang.T($"この国の{g.Title}チャンネルは見つかりませんでした", $"No {g.Title} channels were found for this country."));

                int deadCount = 0;
                if (_prefs.CheckStreams)
                {
                    var http = AppHttp.Http(Updater.CurrentVersion(this));
                    var dead = await StreamChecker.FindDeadAsync(http, items, (done, total) =>
                        RunOnUiThread(() => dialog.SetMessage(Lang.T($"「{title}」のチャンネルがつながるか確認しています… {done}/{total}", $"Checking which \"{title}\" channels are reachable… {done}/{total}"))));
                    deadCount = dead.Count;
                    items = PlaylistMerger.DeadToEnd(items, dead);

                    // 1つもつながらず、設定が「スキップする」なら、保存もプレイヤーへの受け渡しもしない
                    if (deadCount >= items.Count && _prefs.SkipWhenNoneReachable)
                    {
                        dialog.Dismiss();
                        ShowSkippedToast(items.Count);
                        return;
                    }
                }

                var bytes = System.Text.Encoding.UTF8.GetBytes(PlaylistMerger.Build(items));
                _store.SaveIfChanged(entry.Key, bytes, Now());
                dialog.Dismiss();

                var msg = Lang.T($"{items.Count}チャンネル", $"{items.Count} channels");
                if (_prefs.CheckStreams) msg += deadCount > 0
                    ? Lang.T($"（つながらない{deadCount}件は末尾）", $" ({deadCount} unreachable moved to the end)")
                    : Lang.T("（すべてつながりました）", " (all reachable)");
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
                        .SetTitle(Lang.T("取得できませんでした", "Could not get the playlist"))!
                        .SetMessage(Lang.T("取得できませんでした。保存済みのリストで再生しますか？", "Could not get the playlist. Play the saved list instead?"))!
                        .SetPositiveButton(Lang.T("再生する", "Play"), (s, e) =>
                        {
                            _store.MarkPlayed(entry.Key, Now());
                            PlayerLauncher.Play(this, _prefs, entry.Key, title, null);
                        })!
                        .SetNegativeButton(Lang.T("やめる", "Cancel"), (s, e) => { })!
                        .Show();
                }
                else
                {
                    var reason = ex is InvalidOperationException ? ex.Message : Lang.T("ネットワークの接続を確認してください。", "Please check your network connection.");
                    Updater.ShowMessage(this, Lang.T("取得できませんでした", "Could not get the playlist"),
                        Lang.T($"「{title}」を用意できませんでした。\n{reason}", $"Could not prepare \"{title}\".\n{reason}"));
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
            Toast.MakeText(this, added
                    ? Lang.T($"「{entry.Display}」をお気に入りに登録しました", $"Added \"{entry.Display}\" to favorites")
                    : Lang.T($"「{entry.Display}」をお気に入りから外しました", $"Removed \"{entry.Display}\" from favorites"),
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
            // 設定で言語を切り替えて戻ってきたら、画面を作り直す
            if (LocaleHelper.IsJapanese(this) != _createdJa)
            {
                Recreate();
                return;
            }
            if (_sourcesSig.Length > 0 && _sourcesSig != _prefs.SourcesSignature)
            {
                Render();
                _ = RefreshCatalogAsync(manual: false);
            }
        }

        // ---------------- 国の一覧の取得（オンにしているサイトから同時に） ----------------

        /// <summary>GitHub API を使う取得を、自動で行う間隔。</summary>
        private static readonly TimeSpan ApiRefreshInterval = TimeSpan.FromHours(6);

        private async Task RefreshCatalogAsync(bool manual)
        {
            if (_refreshing) return;
            _refreshing = true;
            try
            {
            _txtStatus.Text = Lang.T("国の一覧を取得しています…", "Getting the country list…");
            var http = AppHttp.Http(Updater.CurrentVersion(this));
            var enabled = Sources.All.Where(s => s != SourceId.GitHubTopics && _prefs.IsSourceEnabled(s)).ToList();
            // GitHub API を使うサイト（Free-TV・iptv-org）は、自動のときは6時間に1回だけ取り直す
            // （GitHub API は回線ごとに1時間60回まで。使い切ると更新の確認などもできなくなるため）
            if (!manual)
                enabled = enabled.Where(s => s == SourceId.Nexonic
                                             || !Sources.CacheIsFresh(FilesDir!.AbsolutePath, s, ApiRefreshInterval)).ToList();
            var failed = new List<string>();

            var tasks = enabled.Select(async src =>
            {
                try
                {
                    var keys = await Sources.FetchListAsync(http, src);
                    try { Sources.SaveCache(FilesDir!.AbsolutePath, src, keys); } catch (Exception) { /* 保存できなくても使う */ }
                    return (src, keys: (List<string>?)keys);
                }
                catch (Exception)
                {
                    return (src, keys: (List<string>?)null);
                }
            }).ToList();

            var results = await Task.WhenAll(tasks);
            if (IsFinishing || IsDestroyed) return; // 言語の切り替えなどで、この画面はもう閉じられた
            foreach (var (src, keys) in results)
            {
                if (keys != null) _lists[src] = keys;
                else failed.Add(Sources.DisplayName(src));
            }

            Render();
            int count = _countryEntries.Count;
            _txtStatus.Text = failed.Count == 0
                ? Lang.T($"国の一覧を更新しました（{count}か国・地域）", $"Country list updated ({count} countries)")
                : Lang.T($"国の一覧を更新しました（{count}か国・地域）　※{string.Join("・", failed)} は取得できず、保存済みの一覧を使っています",
                         $"Country list updated ({count} countries)   * Could not get from {string.Join(", ", failed)}; using the saved list");
            if (manual && failed.Count > 0)
                Toast.MakeText(this, Lang.T($"{string.Join("・", failed)} から国の一覧を取得できませんでした", $"Could not get the country list from {string.Join(", ", failed)}"), ToastLength.Long)!.Show();
            if (_prefs.IsSourceEnabled(SourceId.GitHubTopics)
                && (manual || TopicCatalog.IsDue(FilesDir!.AbsolutePath, ApiRefreshInterval)))
            {
                _txtStatus.Text += Lang.T("　追加リストを探索しています…", "   Discovering additional lists…");
                try
                {
                    _topics = await TopicCatalog.RefreshAsync(http, FilesDir!.AbsolutePath);
                    if (IsFinishing || IsDestroyed) return;
                    Render();
                    _txtStatus.Text = Lang.T(
                        $"{_countryEntries.Count}か国・地域／追加リスト候補 {_topics.Playlists.Count}件（未確認 {_topics.Pending}件）。一覧を更新すると探索を続けます。",
                        $"{_countryEntries.Count} countries / {_topics.Playlists.Count} candidate lists ({_topics.Pending} pending). Refresh to continue discovery.");
                    if (_topics.Failures.Count > 0 || failed.Count > 0)
                        _txtStatus.Text += Lang.T("　※一部を取得できませんでした。取得済みの情報を使っています。", "   * Some requests failed; using available data.");
                }
                catch (Exception)
                {
                    if (!IsFinishing && !IsDestroyed)
                        _txtStatus.Text += Lang.T("　追加リストは更新できませんでした。", "   Could not refresh additional lists.");
                }
            }
            }
            finally { _refreshing = false; }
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
                .SetMessage(Lang.T($"「{entry.Display}」のプレイリストを取得しています…", $"Getting the \"{entry.Display}\" playlist…"))!
                .SetCancelable(false)!
                .Create()!;
            dialog.Show();

            try
            {
                var urls = UnifiedCatalog.SourceUrls(entry, _prefs.IsSourceEnabled);
                var useTopics = _prefs.IsSourceEnabled(SourceId.GitHubTopics) && _topics.Countries.Contains(entry.Key);
                if (urls.Count == 0 && !useTopics) throw new InvalidOperationException(Lang.T("オンにしているサイトにこの国はありません", "None of the enabled sites has this country."));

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
                if (useTopics)
                {
                    var additional = await TopicCatalog.FetchCountryAsync(http, _topics, entry.Key);
                    if (additional.Items.Count > 0) ok.Add(additional.Items);
                    if (additional.Failed.Count > 0) failed.Add(Sources.DisplayName(SourceId.GitHubTopics));
                }
                if (ok.Count == 0) throw new InvalidDataException(Lang.T("どのサイトからも取得できませんでした", "Could not get it from any site."));

                // 2) 1本にまとめる（同じ URL は1つだけ）
                var merged = PlaylistMerger.Merge(ok);
                if (merged.Count == 0) throw new InvalidDataException(Lang.T("チャンネルがありませんでした", "There were no channels."));

                // 3) つながるか確かめて、つながらないものを末尾へ
                int deadCount = 0;
                if (_prefs.CheckStreams)
                {
                    dialog.SetMessage(Lang.T($"「{entry.Display}」のチャンネルがつながるか確認しています…", $"Checking which \"{entry.Display}\" channels are reachable…"));
                    var dead = await StreamChecker.FindDeadAsync(http, merged, (done, total) =>
                        RunOnUiThread(() => dialog.SetMessage(Lang.T($"「{entry.Display}」のチャンネルがつながるか確認しています… {done}/{total}", $"Checking which \"{entry.Display}\" channels are reachable… {done}/{total}"))));
                    deadCount = dead.Count;
                    merged = PlaylistMerger.DeadToEnd(merged, dead);

                    // 1つもつながらず、設定が「スキップする」なら、保存もプレイヤーへの受け渡しもしない
                    if (deadCount >= merged.Count && _prefs.SkipWhenNoneReachable)
                    {
                        dialog.Dismiss();
                        ShowSkippedToast(merged.Count);
                        return;
                    }
                }

                var bytes = System.Text.Encoding.UTF8.GetBytes(PlaylistMerger.Build(merged));
                _store.SaveIfChanged(entry.Key, bytes, Now());
                dialog.Dismiss();

                var msg = Lang.T($"{merged.Count}チャンネル", $"{merged.Count} channels");
                if (_prefs.CheckStreams) msg += deadCount > 0
                    ? Lang.T($"（つながらない{deadCount}件は末尾）", $" ({deadCount} unreachable moved to the end)")
                    : Lang.T("（すべてつながりました）", " (all reachable)");
                if (failed.Count > 0) msg += Lang.T($"\n{string.Join("・", failed)} からは取得できませんでした", $"\nCould not get from {string.Join(", ", failed)}");
                Toast.MakeText(this, msg, ToastLength.Long)!.Show();
                PlayStored(entry);
            }
            catch (Exception ex)
            {
                dialog.Dismiss();
                if (_store.Has(entry.Key))
                {
                    new AlertDialog.Builder(this)
                        .SetTitle(Lang.T("取得できませんでした", "Could not get the playlist"))!
                        .SetMessage(Lang.T("取得できませんでした。保存済みのリストで再生しますか？", "Could not get the playlist. Play the saved list instead?"))!
                        .SetPositiveButton(Lang.T("再生する", "Play"), (s, e) => PlayStored(entry))!
                        .SetNegativeButton(Lang.T("やめる", "Cancel"), (s, e) => { })!
                        .Show();
                }
                else
                {
                    var reason = ex is InvalidOperationException ? ex.Message : Lang.T("ネットワークの接続を確認してください。", "Please check your network connection.");
                    Updater.ShowMessage(this, Lang.T("取得できませんでした", "Could not get the playlist"),
                        Lang.T($"「{entry.Display}」のプレイリストを取得できませんでした。\n{reason}", $"Could not get the \"{entry.Display}\" playlist.\n{reason}"));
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

        /// <summary>つながるチャンネルが無く、設定によりプレイヤーに渡さなかったときの知らせ。</summary>
        private void ShowSkippedToast(int total) =>
            Toast.MakeText(this,
                Lang.T($"つながるチャンネルがありませんでした（{total}件すべて応答なし）。設定により再生をスキップしました",
                       $"No reachable channels (none of {total} responded). Skipped playback as set in Settings."),
                ToastLength.Long)!.Show();

        private static string Utf8(byte[] data) =>
            System.Text.Encoding.UTF8.GetString(data).TrimStart('\uFEFF');

        private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }
}

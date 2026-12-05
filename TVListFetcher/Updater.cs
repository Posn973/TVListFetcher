using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using System.Net;
using TVListFetcher.Core;

namespace TVListFetcher
{
    /// <summary>
    /// 自動更新：起動のたびに GitHub Releases の最新版を確認し、
    /// 新しい版があれば「最新版 x.x.x があります」と表示して apk をダウンロード・インストールする。
    /// </summary>
    public static class Updater
    {
        /// <summary>この起動ですでに自動確認したか（画面の作り直しで何度も聞かないため）。</summary>
        public static bool CheckedThisRun { get; private set; }

        public static string CurrentVersion(Context ctx)
        {
            try
            {
                var info = ctx.PackageManager!.GetPackageInfo(ctx.PackageName!, (PackageInfoFlags)0);
                return info?.VersionName ?? "0";
            }
            catch (PackageManager.NameNotFoundException)
            {
                return "0";
            }
        }

        /// <param name="manual">設定の「更新を確認」から呼んだとき true（最新でも結果を表示する）。</param>
        public static async Task CheckAsync(Activity activity, bool manual)
        {
            CheckedThisRun = true;
            var current = CurrentVersion(activity);
            UpdateInfo? info;
            // まず GitHub API を使わない方法で確かめる（API の回数制限に引っかからないため）
            var web = await LatestViaWebAsync(current);
            if (web != null)
            {
                info = web;
            }
            else try
            {
                var http = AppHttp.Http(current);
                using var req = new HttpRequestMessage(HttpMethod.Get, UpdateInfo.LatestReleaseApi);
                req.Headers.Accept.ParseAdd("application/vnd.github+json");
                using var res = await http.SendAsync(req);
                if (res.StatusCode == HttpStatusCode.NotFound)
                {
                    if (manual) ShowMessage(activity, Lang.T("更新の確認", "Check for updates"), Lang.T("公開されている版がまだありません。", "No version has been published yet."));
                    return;
                }
                if (res.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                {
                    if (manual) ShowMessage(activity, Lang.T("更新の確認", "Check for updates"),
                        Lang.T("GitHub への問い合わせ回数の上限（1時間に60回）に達しています。\n1時間ほどたってから、もう一度確認してください。",
                               "The GitHub request limit (60 per hour) has been reached.\nPlease try again in about an hour."));
                    return;
                }
                res.EnsureSuccessStatusCode();
                info = UpdateInfo.ParseLatestRelease(await res.Content.ReadAsStringAsync());
            }
            catch (Exception ex)
            {
                if (manual) ShowMessage(activity, Lang.T("更新の確認", "Check for updates"), Lang.T("更新を確認できませんでした。\n", "Could not check for updates.\n") + ex.Message);
                return;
            }

            if (activity.IsFinishing || activity.IsDestroyed) return;

            if (info == null || UpdateInfo.CompareVersions(info.Version, current) <= 0)
            {
                if (manual) ShowMessage(activity, Lang.T("更新の確認", "Check for updates"), Lang.T($"最新版です（バージョン {current}）。", $"You have the latest version ({current})."));
                return;
            }

            new AlertDialog.Builder(activity)
                .SetTitle(Lang.T("最新版があります", "Update available"))!
                .SetMessage(Lang.T($"最新版 {info.Version} があります（今の版 {current}）。\n更新しますか？", $"Version {info.Version} is available (you have {current}).\nUpdate now?"))!
                .SetPositiveButton(Lang.T("更新する", "Update"), async (s, e) => await DownloadAndInstallAsync(activity, info, current))!
                .SetNegativeButton(Lang.T("あとで", "Later"), (s, e) => { })!
                .Show();
        }

        private static async Task DownloadAndInstallAsync(Activity activity, UpdateInfo info, string current)
        {
            var dir = FileShareProvider.UpdateDir(activity);
            Directory.CreateDirectory(dir);
            foreach (var old in Directory.GetFiles(dir))
                try { File.Delete(old); } catch (IOException) { }

            var path = Path.Combine(dir, info.AssetName);
            var progress = new AlertDialog.Builder(activity)
                .SetTitle(Lang.T("最新版をダウンロード中", "Downloading the update"))!
                .SetMessage("0%")!
                .SetCancelable(false)!
                .Create()!;
            progress.Show();

            try
            {
                var http = AppHttp.Http(current);
                using (var res = await http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
                {
                    res.EnsureSuccessStatusCode();
                    long total = res.Content.Headers.ContentLength ?? info.Size;
                    await using var src = await res.Content.ReadAsStreamAsync();
                    await using var dst = File.Create(path);
                    var buf = new byte[81920];
                    long done = 0;
                    int lastPct = -1;
                    int n;
                    while ((n = await src.ReadAsync(buf)) > 0)
                    {
                        await dst.WriteAsync(buf.AsMemory(0, n));
                        done += n;
                        if (total > 0)
                        {
                            int pct = (int)(done * 100 / total);
                            if (pct != lastPct) { lastPct = pct; progress.SetMessage($"{pct}%"); }
                        }
                    }
                }
                if (info.Size > 0 && new FileInfo(path).Length != info.Size)
                    throw new IOException(Lang.T("ダウンロードしたファイルの大きさが合いません", "The downloaded file size does not match."));
            }
            catch (Exception ex)
            {
                progress.Dismiss();
                ShowMessage(activity, Lang.T("更新", "Update"), Lang.T("ダウンロードできませんでした。\n", "Could not download the update.\n") + ex.Message);
                return;
            }
            progress.Dismiss();

            // ダウンロードした apk の中の版番号が、ファイル名の版番号と合っているか確かめる。
            // （名前だけ変えた apk だと、入れても版が上がらず「最新版があります」が出続けるため）
            var apkVersion = ApkVersionName(activity, path);
            if (apkVersion != null && UpdateInfo.CompareVersions(apkVersion, info.Version) != 0)
            {
                ShowMessage(activity, Lang.T("更新", "Update"),
                    Lang.T($"公開されている apk の中身の版（{apkVersion}）が、ファイル名の版（{info.Version}）と合いません。\n作者に連絡してください。",
                           $"The published apk contains version {apkVersion}, but its file name says {info.Version}.\nPlease contact the author."));
                return;
            }

            // 「不明なアプリのインストール」の許可（Android 8 以降）
            if (Build.VERSION.SdkInt >= BuildVersionCodes.O && !activity.PackageManager!.CanRequestPackageInstalls())
            {
                new AlertDialog.Builder(activity)
                    .SetTitle(Lang.T("インストールの許可が必要です", "Permission needed"))!
                    .SetMessage(Lang.T("TVList Fetcher に「不明なアプリのインストール」を許可してください。\n許可したあと、設定の「更新を確認」からもう一度更新してください。", "Please allow TVList Fetcher to \"install unknown apps\".\nThen update again from \"Check for updates\" in Settings."))!
                    .SetPositiveButton(Lang.T("設定を開く", "Open settings"), (s, e) =>
                    {
                        try
                        {
                            var i = new Intent(Android.Provider.Settings.ActionManageUnknownAppSources,
                                               Android.Net.Uri.Parse("package:" + activity.PackageName));
                            activity.StartActivity(i);
                        }
                        catch (ActivityNotFoundException)
                        {
                            ShowMessage(activity, Lang.T("設定", "Settings"), Lang.T("設定画面を開けませんでした。\n本体の設定で「不明ソースからのアプリ」を許可してください。", "Could not open the settings screen.\nPlease allow \"apps from unknown sources\" in the device settings."));
                        }
                    })!
                    .SetNegativeButton(Lang.T("キャンセル", "Cancel"), (s, e) => { })!
                    .Show();
                return;
            }

            try
            {
                var install = new Intent(Intent.ActionView);
                install.SetDataAndType(FileShareProvider.UpdateUri(info.AssetName), FileShareProvider.ApkMime);
                install.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.NewTask);
                activity.StartActivity(install);
            }
            catch (ActivityNotFoundException)
            {
                ShowMessage(activity, Lang.T("更新", "Update"), Lang.T("インストール画面を開けませんでした。", "Could not open the installer."));
            }
        }

        private static HttpClient? _noRedirect;

        /// <summary>転送先を自分で読むための HttpClient（転送をたどらない）。</summary>
        private static HttpClient NoRedirectHttp(string appVersion)
        {
            if (_noRedirect != null) return _noRedirect;
            var h = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(20) };
            h.DefaultRequestHeaders.UserAgent.ParseAdd($"TVListFetcher/{appVersion}");
            _noRedirect = h;
            return h;
        }

        /// <summary>
        /// github.com/…/releases/latest の転送先（…/releases/tag/v1.0.4）から最新版を調べる。GitHub API は使わない。
        /// 調べられなかったとき（公開版が無い・apk が見つからない・通信できない）は null（API で確かめ直す）。
        /// </summary>
        private static async Task<UpdateInfo?> LatestViaWebAsync(string current)
        {
            try
            {
                var http = NoRedirectHttp(current);
                UpdateInfo? info;
                using (var res = await http.GetAsync(UpdateInfo.LatestReleasePage, HttpCompletionOption.ResponseHeadersRead))
                {
                    var loc = res.Headers.Location;
                    if ((int)res.StatusCode / 100 != 3 || loc == null) return null;
                    var abs = loc.IsAbsoluteUri ? loc : new Uri(new Uri(UpdateInfo.LatestReleasePage), loc);
                    info = UpdateInfo.FromTagUrl(abs.AbsoluteUri);
                }
                if (info == null) return null;
                // その版の apk が「TVListFetcher-版.apk」という名前で添付されているか（転送されれば有る）
                using var head = new HttpRequestMessage(HttpMethod.Head, info.DownloadUrl);
                using var hr = await http.SendAsync(head);
                return (int)hr.StatusCode / 100 == 3 || hr.IsSuccessStatusCode ? info : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>apk ファイルの中の版番号（versionName）。読めなければ null（確認をあきらめて続ける）。</summary>
        private static string? ApkVersionName(Context ctx, string apkPath)
        {
            try
            {
                var pi = ctx.PackageManager!.GetPackageArchiveInfo(apkPath, (PackageInfoFlags)0);
                return pi?.VersionName;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static void ShowMessage(Activity activity, string title, string message)
        {
            if (activity.IsFinishing || activity.IsDestroyed) return;
            new AlertDialog.Builder(activity)
                .SetTitle(title)!
                .SetMessage(message)!
                .SetPositiveButton("OK", (s, e) => { })!
                .Show();
        }
    }
}

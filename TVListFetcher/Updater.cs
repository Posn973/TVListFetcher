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
            try
            {
                var http = AppHttp.Http(current);
                using var req = new HttpRequestMessage(HttpMethod.Get, UpdateInfo.LatestReleaseApi);
                req.Headers.Accept.ParseAdd("application/vnd.github+json");
                using var res = await http.SendAsync(req);
                if (res.StatusCode == HttpStatusCode.NotFound)
                {
                    if (manual) ShowMessage(activity, "更新の確認", "公開されている版がまだありません。");
                    return;
                }
                res.EnsureSuccessStatusCode();
                info = UpdateInfo.ParseLatestRelease(await res.Content.ReadAsStringAsync());
            }
            catch (Exception ex)
            {
                if (manual) ShowMessage(activity, "更新の確認", "更新を確認できませんでした。\n" + ex.Message);
                return;
            }

            if (activity.IsFinishing || activity.IsDestroyed) return;

            if (info == null || UpdateInfo.CompareVersions(info.Version, current) <= 0)
            {
                if (manual) ShowMessage(activity, "更新の確認", $"最新版です（バージョン {current}）。");
                return;
            }

            new AlertDialog.Builder(activity)
                .SetTitle("最新版があります")!
                .SetMessage($"最新版 {info.Version} があります（今の版 {current}）。\n更新しますか？")!
                .SetPositiveButton("更新する", async (s, e) => await DownloadAndInstallAsync(activity, info, current))!
                .SetNegativeButton("あとで", (s, e) => { })!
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
                .SetTitle("最新版をダウンロード中")!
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
                    throw new IOException("ダウンロードしたファイルの大きさが合いません");
            }
            catch (Exception ex)
            {
                progress.Dismiss();
                ShowMessage(activity, "更新", "ダウンロードできませんでした。\n" + ex.Message);
                return;
            }
            progress.Dismiss();

            // 「不明なアプリのインストール」の許可（Android 8 以降）
            if (Build.VERSION.SdkInt >= BuildVersionCodes.O && !activity.PackageManager!.CanRequestPackageInstalls())
            {
                new AlertDialog.Builder(activity)
                    .SetTitle("インストールの許可が必要です")!
                    .SetMessage("TVList Fetcher に「不明なアプリのインストール」を許可してください。\n許可したあと、設定の「更新を確認」からもう一度更新してください。")!
                    .SetPositiveButton("設定を開く", (s, e) =>
                    {
                        try
                        {
                            var i = new Intent(Android.Provider.Settings.ActionManageUnknownAppSources,
                                               Android.Net.Uri.Parse("package:" + activity.PackageName));
                            activity.StartActivity(i);
                        }
                        catch (ActivityNotFoundException)
                        {
                            ShowMessage(activity, "設定", "設定画面を開けませんでした。\n本体の設定で「不明ソースからのアプリ」を許可してください。");
                        }
                    })!
                    .SetNegativeButton("キャンセル", (s, e) => { })!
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
                ShowMessage(activity, "更新", "インストール画面を開けませんでした。");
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

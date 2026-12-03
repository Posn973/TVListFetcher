using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace TVListFetcher.Core
{
    /// <summary>
    /// 渡す前に、各チャンネルの URL がつながるかを短く確かめる。
    /// 応答があれば「つながる」。決められた時間内に応答が無いもの・エラーのものは「つながらない」。
    /// ※ 応答があっても映るとは限らない。海外向け配信は国内から止められていることもある。
    /// </summary>
    public static class StreamChecker
    {
        public static readonly TimeSpan PerRequestTimeout = TimeSpan.FromSeconds(4);
        /// <summary>全体の制限時間：基本10秒。件数が多いとき（音楽のアメリカなど）は延ばし、最大30秒。</summary>
        public static TimeSpan TotalBudgetFor(int count) => TimeSpan.FromSeconds(Math.Clamp(count / 6.0, 10, 30));
        public const int MaxParallel = 12;

        /// <returns>つながらなかった URL の集合。</returns>
        public static async Task<HashSet<string>> FindDeadAsync(
            HttpClient http, IReadOnlyList<M3uItem> items, Action<int, int>? progress = null, CancellationToken ct = default)
        {
            var targets = items.Where(i => IsHttp(i.Url)).ToList();   // rtmp などは確かめられないので残す
            var alive = new ConcurrentDictionary<string, bool>();
            int done = 0;
            progress?.Invoke(0, targets.Count);

            using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
            budget.CancelAfter(TotalBudgetFor(targets.Count));
            using var gate = new SemaphoreSlim(MaxParallel);

            var tasks = targets.Select(async item =>
            {
                try
                {
                    await gate.WaitAsync(budget.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { return; }
                try
                {
                    if (await ProbeAsync(http, item, budget.Token).ConfigureAwait(false)) alive[item.Url] = true;
                }
                finally
                {
                    gate.Release();
                    progress?.Invoke(Interlocked.Increment(ref done), targets.Count);
                }
            }).ToList();

            try { await Task.WhenAll(tasks).ConfigureAwait(false); }
            catch (OperationCanceledException) { }

            return new HashSet<string>(targets.Where(t => !alive.ContainsKey(t.Url)).Select(t => t.Url));
        }

        private static bool IsHttp(string url) =>
            url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

        private static async Task<bool> ProbeAsync(HttpClient http, M3uItem item, CancellationToken ct)
        {
            using var one = CancellationTokenSource.CreateLinkedTokenSource(ct);
            one.CancelAfter(PerRequestTimeout);
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, item.Url);
                if (!string.IsNullOrEmpty(item.Referrer)) req.Headers.TryAddWithoutValidation("Referer", item.Referrer);
                if (!string.IsNullOrEmpty(item.UserAgent)) req.Headers.TryAddWithoutValidation("User-Agent", item.UserAgent);
                // 中身は読まず、応答の見出しだけ受け取る
                using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, one.Token).ConfigureAwait(false);
                return res.IsSuccessStatusCode;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}

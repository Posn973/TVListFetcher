using System.Net.Http;

namespace TVListFetcher
{
    /// <summary>アプリ全体で1つだけ使う HttpClient。</summary>
    public static class AppHttp
    {
        private static HttpClient? _http;

        public static HttpClient Http(string appVersion)
        {
            if (_http != null) return _http;
            var h = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            // GitHub API は User-Agent が無いと拒否する
            h.DefaultRequestHeaders.UserAgent.ParseAdd($"TVListFetcher/{appVersion}");
            _http = h;
            return h;
        }
    }
}

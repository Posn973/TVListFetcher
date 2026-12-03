using System.Globalization;

namespace TVListFetcher.Core
{
    /// <summary>
    /// 表示する言語。端末の言語が日本語なら日本語、それ以外（英語・フランス語など）はすべて英語。
    /// 画面の起動時に Android 側から Ja を設定する（MainActivity / SettingsActivity）。
    /// </summary>
    public static class Lang
    {
        public static bool Ja { get; set; } =
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja";

        /// <summary>日本語と英語のどちらかを返す。</summary>
        public static string T(string ja, string en) => Ja ? ja : en;
    }
}

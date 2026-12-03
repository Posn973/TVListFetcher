using Android.Content;
using Android.Content.Res;
using TVListFetcher.Core;

namespace TVListFetcher
{
    /// <summary>
    /// 表示言語の決め方：
    ///   ・設定で選んだ言語があればそれ（設定の「English」「日本語」ボタン）
    ///   ・無ければ端末の言語（日本語なら日本語、それ以外は英語）＝自動
    /// 各画面の AttachBaseContext で Wrap を呼ぶと、画面の文字（strings.xml）とコード内の文字（Lang.T）の両方が切り替わる。
    /// </summary>
    public static class LocaleHelper
    {
        private const string PrefsName = "tvlf_settings";   // AppPrefs と同じ保存先
        private const string KeyLanguage = "language";       // "ja" / "en"（無ければ自動）

        /// <summary>端末そのものの言語が日本語か。</summary>
        public static bool DeviceIsJapanese
        {
            get
            {
                var locales = Resources.System?.Configuration?.Locales;
                var lang = locales != null && locales.Size() > 0 ? locales.Get(0)?.Language : Java.Util.Locale.Default?.Language;
                return lang == "ja";
            }
        }

        /// <summary>設定で選んだ言語（"ja" / "en"）。自動なら null。</summary>
        public static string? GetOverride(Context ctx) =>
            ctx.GetSharedPreferences(PrefsName, FileCreationMode.Private)?.GetString(KeyLanguage, null);

        /// <summary>いま日本語で表示するか。</summary>
        public static bool IsJapanese(Context ctx) => GetOverride(ctx) switch
        {
            "ja" => true,
            "en" => false,
            _ => DeviceIsJapanese,
        };

        /// <summary>
        /// 言語を切り替える。選んだ言語が端末の言語と同じなら「自動」に戻す
        /// （端末の言語を変えたときに、また自動で追いかけるように）。
        /// </summary>
        public static void SetJapanese(Context ctx, bool ja)
        {
            var edit = ctx.GetSharedPreferences(PrefsName, FileCreationMode.Private)!.Edit()!;
            if (ja == DeviceIsJapanese) edit.Remove(KeyLanguage);
            else edit.PutString(KeyLanguage, ja ? "ja" : "en");
            edit.Commit(); // すぐ画面を作り直すので、確実に保存してから
        }

        /// <summary>画面の Context を、選んだ言語のものに包み直す（AttachBaseContext から呼ぶ）。</summary>
        public static Context Wrap(Context baseContext)
        {
            bool ja = IsJapanese(baseContext);
            Lang.Ja = ja;
            var config = new Configuration(baseContext.Resources!.Configuration);
            config.SetLocale(new Java.Util.Locale(ja ? "ja" : "en"));
            return baseContext.CreateConfigurationContext(config)!;
        }
    }
}

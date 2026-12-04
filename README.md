# TVList Fetcher

**[English](README_en.md)** | 日本語

3つのサイト（[Free-TV/IPTV](https://github.com/Free-TV/IPTV)、[Nexonic IPTV](https://github.com/nexonic-technologies/nexonic-iptv)、
[iptv-org](https://github.com/iptv-org/iptv)）から国別のテレビ・プレイリストを取得して1本にまとめ、
Stick Player などのプレイヤーに渡して再生するランチャーアプリです。さらに、GitHub Topics の追加リストも国別に統合します。
Fire TV（リモコン操作）とスマホ（タッチ操作）の両方で使えます。

- パッケージ名：`io.github.posn973.tvlistfetcher`
- 対応：Fire TV Stick 4K Max（第1世代・第2世代）、Android 12 以降のスマホ
- 1本の apk に 32bit（Fire TV）と 64bit（スマホ）の両方が入っています
- 表示言語：端末の言語が日本語なら日本語、それ以外は英語（英語のときは国を A〜Z で分けます）。設定から切り替えることもできます

## 使い方

1. 起動すると、GitHub から国の一覧を取得して五十音順に表示します。
2. 国を選ぶと、オンにしているサイトから同時に最新のプレイリストを取得し、1本にまとめてプレイヤーに渡します。
   - 同じ URL のチャンネルは1つにまとめます（優先順：Free-TV → Nexonic → iptv-org）。
   - 渡す前に各チャンネルがつながるかを確かめ（最大10秒）、つながらないものは末尾に回します。
   - 一部のサイトから取得できなくても、残りのサイトの分で再生します。
3. 初めて再生するときは、プレイヤーを選ぶ画面が出ます。
   - **一回のみ**：今回だけそのプレイヤーで再生します
   - **常時**：次からは選ぶ画面を出さずに、そのプレイヤーで再生します
4. 画面の分け方
   - **Fire TV**：3列。左に「◎ 国別／♪ 音楽／◆ ニュース／● スポーツ／★ アニメ・キッズ／▶ 映画／☀ 天気」、
     真ん中に「あ行・か行…・その他」、右にその行の国。上下で動かすだけで右側が切り替わり、決定ボタンで右の列へ移ります。
   - **スマホ**：上にタブ2段（1段目：国別・ジャンル、2段目：あ行・か行…）。
   - ジャンルを選ぶと、3サイトのジャンル別チャンネル（全世界）を国ごとに表示します（例「日本（12）」）。
     国を選ぶと、その国のチャンネルだけを確かめて渡します。国の分からないチャンネルは「その他」の行の「国不明」です。
   - アニメ・キッズは iptv-org の「animation」「kids」と Nexonic の「kids」を合わせたものです。
   - Free-TV のニュース・映画・音楽（zz_ のファイル）はジャンルのほうに入れています。
5. 一覧の国を**長押し**（リモコンでは**メニューボタン**）すると、お気に入りの登録・解除ができます。
   お気に入りは画面の上側に表示されます。
6. リンクが切れたときは、もう一度その国を選んでください。毎回最新のプレイリストを取り直します。

### プレイリストの保存

- 取得したプレイリストは端末に保存されます（最大10か国分）。
- 取得するたびにハッシュ（SHA-256）を比べて、内容が変わっていれば上書きします。
- 10か国を超えると、「最後に再生した日」が古いものから消えます（お気に入りの登録は消えません）。
- 取得できなかったときは、保存済みのリストで再生するかどうかを聞きます。
- アプリを更新しても設定は引き継がれます。アンインストールすると全部消えます。
- 保存先はアプリ専用フォルダー（`/data/data/io.github.posn973.tvlistfetcher/files/playlists/`）です。
  プレイリストを手元に残したいときは、Stick Player のメニューから保存できます。

### 設定

| 項目 | 内容 |
|---|---|
| 言語 | 日本語のときは「English」、英語のときは「日本語」ボタン。押すと切り替わります（端末と同じ言語を選ぶと自動に戻ります） |
| 取得するサイト | Free-TV・Nexonic・iptv-org をそれぞれオン・オフ（最低1つはオン） |
| つながるか確かめる | オンのとき、つながらないチャンネルを末尾に回す |
| つながるチャンネルが無いとき | 「渡す」（標準）／「スキップする」。スキップのときは1つもつながらなければプレイヤーを起動せず、リストも保存しません（確かめる設定がオンのときだけ） |
| プレイヤーをクリア | 「常時」で選んだプレイヤーを解除し、次の再生で選び直します |
| 渡し方 | 保存したファイル（標準）／GitHub の URL。URL のときは合わせたリストではなく、最初のサイトのリストをそのまま渡します |
| 保存したプレイリストをクリア | 保存したプレイリストを全部消します（お気に入りとプレイヤー設定は残ります） |
| 更新を確認 | GitHub の Releases に新しい版があるか確認します（起動のたびにも自動で確認します） |

## GitHub Topics の追加リスト

設定の「GitHub Topics」をオンにすると、次のトピックに掲載されたリポジトリの M3U / M3U8 を取得します（初期値はオン）。

- https://github.com/topics/iptv
- https://github.com/topics/iptv-playlist
- https://github.com/topics/tv-channels

サブフォルダーのリストと、ルート README.md に書かれた HTTP(S) の M3U / M3U8 リンクを探索します。同じリポジトリやリスト URL は重複登録しません。国別ファイル名とチャンネルの `tvg-country` / `tvg-id` から分類し、判定できないチャンネルは「その他」行の「国不明」に表示します。混在リストは選んだ国だけを抽出します。既存3サイトを優先し、追加分も同じ配信 URL は1つにまとめます（URL のパス・クエリの大文字小文字は区別します）。

端末と GitHub の負荷を抑えるため、1回の更新で各トピック1ページ、最大12リポジトリ、12総合リストを順次確認します（全体は最大60秒）。ページ送りと未確認項目は保存され、「一覧を更新」で続きを探索します。国別ファイル名から判定したリストは国を選んだときに取得・検証します。画面の候補数は、再生確認済みの件数ではありません。

GitHub のレート制限や通信失敗時は、取得済みの一覧を残します。リポジトリは7日、総合リストの国情報は1日を目安に再確認し、再生時にはリスト本文を取り直します。追加元は設定でまとめてオフにできます。追加分は現在「国別」の対象で、既存のジャンルタブは従来の3サイトを使います。「URLで渡す」は従来どおり既存サイトの最初のリストになります。統合した内容には「保存したファイル」を使ってください。

ログインが必要なリスト、スクリプトの実行が必要な生成先、TXT独自形式、拡張子のない外部API、READMEから別ページを辿った先は対象外です。HLSの映像断片や画質一覧、HTMLエラーページはチャンネルリストに混ぜません。16 MiBを超える応答とGitHubが省略した巨大ツリーは未取得として扱います。

回帰テスト: `dotnet run --project Tests/Tests.csproj`。実際のGitHub取得を含める場合は末尾に `-- --live` を付けます。

## ビルド方法（Visual Studio 2026）

必要なもの：Visual Studio 2026 と「.NET マルチプラットフォーム アプリ UI 開発」（.NET 10 の Android）

1. `TVListFetcher.sln` を Visual Studio で開きます。
2. Fire TV やスマホを USB / adb でつなぎ、「Debug」で実行するとそのまま入ります。

### 公開用（署名つき）の apk を作る

署名には **Stick Player とは別の鍵**を使います。鍵をなくすと、それ以降の版を上書き更新できなくなるので、
`keystore` フォルダーは必ずバックアップしてください（GitHub には上げません）。

**1. 署名鍵を作る（最初の1回だけ）**

```bat
cd "C:\ProgramC#\TVList Fetcher"
mkdir keystore
"C:\Program Files\Android\openjdk\jdk-21.0.8\bin\keytool.exe" -genkeypair -v -keystore keystore\tvlistfetcher.keystore -alias tvlistfetcher -keyalg RSA -keysize 2048 -validity 10000
```

（keytool は Visual Studio と一緒に入った OpenJDK のものです。フォルダー名が違うときは `C:\Program Files\Android\openjdk` の中を確認してください）
パスワードを聞かれるので決めて入力します（ストアと鍵は同じパスワードにします）。

**2. パスワードを環境変数に入れる（最初の1回だけ）**

```bat
setx TVLF_KEYPASS "決めたパスワード"
```

入れたあと、Visual Studio とコマンドプロンプトを開き直してください。

**3. ビルドする**

```bat
cd "C:\ProgramC#\TVList Fetcher\TVListFetcher"
dotnet publish -c Release
```

`release\TVListFetcher-1.0.0.apk` ができます（自動更新はこの名前で探します）。

### 版を上げるとき

`TVListFetcher\TVListFetcher.csproj` の2か所を変更します。

```xml
<ApplicationDisplayVersion>1.0.1</ApplicationDisplayVersion>  <!-- 表示する版番号 -->
<ApplicationVersion>2</ApplicationVersion>                     <!-- 毎回1ずつ増やす -->
```

### GitHub に公開する（自動更新のため）

1. リポジトリ `Posn973/TVListFetcher` の Releases で新しいリリースを作ります（タグ例：`v1.0.1`）。
2. `release\TVListFetcher-1.0.1.apk` を**そのままのファイル名で**添付して公開します。
3. 古い版を入れている端末では、次に起動したときに「最新版 1.0.1 があります」と表示されます。

※ 自動更新でインストールするには、端末側で TVList Fetcher に「不明なアプリのインストール」の許可が必要です
（初回は案内が出ます）。

## アイコン

自作のアイコンです。元の画像は `icon_src` フォルダー（正方形 `icon_square.png`、横長 `banner_wide.png`）にあり、
`TVListFetcher/Resources` の次のファイルはそこから縮小して作っています。

| ファイル | 大きさ |
|---|---|
| `mipmap-mdpi/appicon.png` | 48×48 |
| `mipmap-hdpi/appicon.png` | 72×72 |
| `mipmap-xhdpi/appicon.png` | 96×96 |
| `mipmap-xxhdpi/appicon.png` | 144×144 |
| `mipmap-xxxhdpi/appicon.png` | 192×192 |
| `drawable-xhdpi/banner.png` | 320×180（Fire TV のホーム・アプリ一覧用） |

## ファイル構成

| ファイル | 役割 |
|---|---|
| `Core/CountryNames.cs` | 国名の日本語対応表と五十音順の並べ替え（「国 ＞ 地域」表示もここ） |
| `Core/CountryCatalog.cs` | Free-TV の内蔵一覧 |
| `Core/IsoCountries.cs` | 国コード（jp など）の日本語名と、Free-TV の英語名→国コードの対応表 |
| `Core/Sources.cs` | 3サイトの URL・国の一覧の取得と保存 |
| `Core/UnifiedCatalog.cs` | 3サイトの国の一覧を国ごとに1件にまとめる |
| `Core/PlaylistMerger.cs` | プレイリストを1本にまとめる・つながらないものを末尾へ |
| `Core/StreamChecker.cs` | つながるかの確認（同時12件・1件4秒・全体10秒、件数が多いと最大30秒） |
| `Core/GenreCatalog.cs` | ジャンル（音楽・ニュース・スポーツ・アニメ/キッズ・映画・天気）：3サイトから取得し国ごとに分ける |
| `Core/PlaylistStore.cs` | プレイリストの保存（ハッシュ比較・10件まで・クリア） |
| `Core/Favorites.cs` | お気に入り |
| `Core/UpdateInfo.cs` | 自動更新の版番号の判定 |
| `MainActivity.cs` | メイン画面 |
| `SettingsActivity.cs` | 設定画面 |
| `PlayerLauncher.cs` | プレイヤーの検出・選択（一回のみ／常時）・起動 |
| `FileShareProvider.cs` | 保存したプレイリストと更新用 apk をほかのアプリに渡す仕組み |
| `Updater.cs` | 自動更新（確認・ダウンロード・インストール） |
| `AppPrefs.cs` / `AppHttp.cs` | 設定の保存 / 通信 |

## チャンネル一覧について

チャンネル一覧は Free-TV/IPTV・Nexonic IPTV・iptv-org が公開しているものを、そのつど取得して使います。
このアプリにはチャンネルの情報や映像は含まれていません。リンク先の配信が見られるかどうかは配信元によります。


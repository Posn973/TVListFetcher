# TVList Fetcher

English | **[日本語](README.md)**

TVList Fetcher is a launcher app for Fire TV and Android phones.
It gets country TV playlists from three sites
([Free-TV/IPTV](https://github.com/Free-TV/IPTV), [Nexonic IPTV](https://github.com/nexonic-technologies/nexonic-iptv)
and [iptv-org](https://github.com/iptv-org/iptv)), merges them into one playlist,
and passes it to a player such as Stick Player.
It works with a remote control (Fire TV) and with touch (phones).

- Package name: `io.github.posn973.tvlistfetcher`
- Devices: Fire TV Stick 4K Max (1st and 2nd gen), phones with Android 12 or later
- One apk contains both 32-bit (Fire TV) and 64-bit (phones) code
- Language: Japanese when the device language is Japanese, English otherwise. You can also switch it in Settings

## How to use

1. When the app starts, it gets the country list from GitHub and shows it in alphabetical order.
2. Select a country. The app gets the latest playlists from all enabled sites at the same time,
   merges them into one, and passes it to the player.
   - Channels with the same URL are merged into one (priority: Free-TV → Nexonic → iptv-org).
   - Before playing, the app checks which channels are reachable and moves unreachable ones to the end.
   - If some sites cannot be reached, the app plays what it got from the others.
3. The first time you play, a player selection screen appears.
   - **Just once**: use that player this time only
   - **Always**: use that player from now on without asking
4. Screen layout
   - **Fire TV**: three columns. Left: "◎ Countries / ♪ Music / ◆ News / ● Sports / ★ Anime & Kids / ▶ Movies / ☀ Weather",
     middle: the first letter (A–Z, Other), right: the countries for that letter.
     Moving up and down changes the right side; press OK to move to the right column.
   - **Phones**: two rows of tabs (top: Countries / genres, bottom: A–Z).
   - When you select a genre, the genre channels of the three sites (worldwide) are listed by country, e.g. "Japan (12)".
     Select a country to play that country's channels. Channels with no country are under "Unknown country" in "Other".
   - Anime & Kids combines iptv-org "animation" and "kids" with Nexonic "kids".
5. **Long-press** a country (the **Menu button** on the remote) to add it to or remove it from your favorites.
   Favorites are shown at the top of the screen.
6. If a link is broken, just select the country again. The latest playlist is downloaded every time.
7. The position of the remote-control cursor is shown in light yellow.

### Saved playlists

- Playlists are saved on the device (up to 10 countries).
- Each time a playlist is downloaded, its SHA-256 hash is compared and the file is replaced only when it changed.
- When more than 10 are saved, the ones played least recently are deleted (favorites are kept).
- If a playlist cannot be downloaded, the app asks whether to play the saved one.
- Settings are kept when the app is updated, and everything is deleted when it is uninstalled.
- Playlists are stored in the app's private folder (`/data/data/io.github.posn973.tvlistfetcher/files/playlists/`).
  To keep a playlist, save it from the Stick Player menu.

### Settings

| Item | Description |
|---|---|
| Language | Shows "日本語" in English and "English" in Japanese. Press it to switch (choosing the device language returns to automatic) |
| Sites to use | Turn Free-TV, Nexonic and iptv-org on or off (at least one must be on) |
| Check reachability | When on, unreachable channels are moved to the end |
| When no channel is reachable | "Play anyway" (default) / "Skip". With Skip, the player is not started and the list is not saved when no channel responds (only when checking is on) |
| Clear player | Clears the player chosen with "Always" so you can choose again |
| Pass as | Saved file (default) / GitHub URL. With a URL, the first site's list is passed as is instead of the merged list |
| Clear saved playlists | Deletes all saved playlists (favorites and the player setting are kept) |
| Check for updates | Checks GitHub Releases for a newer version (also checked automatically at every start) |

## Updates

The app checks the latest release on GitHub every time it starts.
When a newer version is found, it shows "Update available" and can download and install it.
The first time, you need to allow TVList Fetcher to "install unknown apps".

## Building (Visual Studio 2026)

Requirements: Visual Studio 2026 with ".NET Multi-platform App UI development" (.NET 10 for Android).

1. Open `TVListFetcher.sln` in Visual Studio.
2. Connect a Fire TV or phone with USB / adb and run "Debug" to install it.

For a signed release build, create your own keystore in `keystore\tvlistfetcher.keystore` (alias `tvlistfetcher`)
and pass the password when building:

```powershell
cd TVListFetcher
dotnet publish -c Release -p:TVLF_KEYPASS="your password"
```

The release asset must be named `TVListFetcher-<version>.apk` (for example `TVListFetcher-1.0.2.apk`),
because the in-app updater uses this name to find the version.

## About the channel lists

The channel lists are published by Free-TV/IPTV, Nexonic IPTV and iptv-org and are downloaded each time.
This app does not contain any channel data or video. Whether a stream can be watched depends on its provider.

## Additional GitHub Topics lists

The new **GitHub Topics** source (enabled by default) discovers M3U/M3U8 files recursively in repositories listed under `iptv`, `iptv-playlist`, and `tv-channels`, plus direct HTTP(S) playlist links in their root README.md. Repositories and playlist URLs are deduplicated. Country filenames and channel `tvg-country` / `tvg-id` metadata determine the country; unclassified channels remain under **Unknown country**. Mixed lists are filtered to the selected country. Existing sources retain priority. Stream URL paths and queries remain case-sensitive when merging.

Discovery is incremental: each refresh reads one page per topic, up to 12 repository trees and 12 mixed lists, with a 60-second overall budget. Page positions and pending candidates are saved. Use **Refresh** again to continue. Candidate counts do not mean verified playable lists. Country-specific files are validated on playback. Previously obtained data survives request failures and rate limits. Repositories are revisited after seven days and mixed-list metadata after one day; playlist bodies are fetched again on playback.

The additional source currently applies to the country view; genre tabs retain their existing three providers. Use file handoff for the merged result: URL handoff retains the original first-provider behavior. Authenticated lists, script-generated resources without direct links, custom TXT formats, extensionless external APIs, and links beyond the root README are not discovered. HLS segment/variant manifests and HTML errors are rejected. Responses over 16 MiB and truncated GitHub trees are reported as failed.

Regression checks: `dotnet run --project Tests/Tests.csproj`. Add `-- --live` to test live discovery and Japan playlist downloads.

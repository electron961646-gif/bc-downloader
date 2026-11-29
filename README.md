# A-Z Downloader

A download manager for Windows in the spirit of Internet Download Manager, written from scratch in C#
(.NET Framework 4.8, which ships with Windows). No licenses, no subscriptions.

## Install

Run `AZDownloader-Setup-1.3.1.exe`. It installs for the current Windows account (no administrator
rights), adds Start menu / desktop shortcuts, a "Convert with A-Z Downloader" entry on audio and video
files in Explorer, optional start-with-Windows, and appears in **Settings > Apps** for uninstalling.

Silent install / uninstall: `AZDownloader-Setup-1.3.1.exe /S` and `uninstall.exe /uninstall /S`.

The installer is not code-signed, so Windows SmartScreen may show "Windows protected your PC" the
first time: click **More info > Run anyway**.

## What's new in 1.3.1

- Updates now come from this repository's GitHub Releases (`electron961646-gif/bc-downloader`), set by default.

## Releasing an update

1. Change the version in `app/AZDownloader/Program.cs`, `app/Properties/AssemblyInfo.cs` and
   `setup/AZDownloader.Setup/` (SetupVersion.cs, Banner.cs, Installer.cs).
2. Write `release-notes/vX.Y.Z.md`, commit and push.
3. Push the tag: `git tag vX.Y.Z && git push origin vX.Y.Z`.

GitHub Actions (`.github/workflows/release.yml`) then builds the installer on Windows with the latest
yt-dlp, FFmpeg and Deno (checksums verified) and publishes the release with `SHA256SUMS`. Installed copies
pick it up within a week, right away after repeated failures, or via Tools > Check for app update now.

## What's new in 1.3.0

- **Right video, right name on Google Drive**: Drive preloads the videos next to the open one; the extension
  now picks the video that is actually open (by the file in the address, the name shown in Drive's header,
  or the stream the player is playing) and names the file after it. If it can't be sure, it asks which one,
  and every menu lists the other videos on the page to switch. Fake tiny "single file" entries are hidden.
- **Updates itself**:
  - yt-dlp: daily, and immediately when a video fails;
  - FFmpeg + Deno: monthly (official builds, SHA-256 checked);
  - the app itself: weekly, and right away after 3 failed videos in a few hours, from the GitHub releases set
    in Options > Connection > Update source (installer + SHA256SUMS checked, installs silently when idle,
    restarts by itself, keeps your settings and download list);
  - the browser extension reloads itself when the app brings newer extension files.

## What's new in 1.2.1

- **Google Drive, IDM-style**: the browser extension now catches the list of streams Drive's own player
  receives (the same thing IDM does), so "Download this video" works on view-only / download-disabled
  Drive videos you can watch - up to the best quality the player has (1080p etc., video + sound joined).
  If the page was opened before the extension loaded, it asks Drive again with your sign-in.
- Google/YouTube sign-ins are handed to the app as a proper cookie file (google.com, googleapis.com,
  youtube.com), so yt-dlp's own requests are signed in too.
- After updating: reload the extension (chrome://extensions > Reload) and refresh open Drive tabs (F5).

## What's new in 1.2.0

- **YouTube works again**: ships the latest yt-dlp (2026.11.23, with the November YouTube fixes) and now
  **updates yt-dlp by itself** (daily, and immediately + one retry whenever a video fails). Tools > "Update
  video engine (yt-dlp) now" (Ctrl+F5) forces it.
- **Reliable video engine by default**: YouTube, Google Drive and other sites are downloaded by yt-dlp itself
  (client emulation, challenge solving, sign-in cookies on every request) instead of re-fetching the stream
  URLs, which sites increasingly refuse (HTTP 403). The old multi-connection "turbo" engine is still in
  Options > Connection, and is used as a fallback.
- **Google Drive**: Drive file links are recognised as videos (view-only / download-disabled videos you have
  access to included, via your sign-in); non-video Drive files fall back to Drive's own download link; the
  extension button on a Drive page uses the Drive page itself.
- **Playlists, channels and Drive folders**: paste one and tick "Download all N videos" - each video is added
  with a numbered name into its own folder.
- **Any site**: every pasted web page that isn't plainly a file is checked for video automatically.
- **Sign-ins that don't break everything**: if the chosen browser's cookies can't be read (Chrome/Edge lock and
  encrypt them), the app continues without them instead of failing every link. New: cookies.txt file option,
  plus Brave/Opera/Vivaldi/Chromium.
- Longer time allowed for slow pages (YouTube challenge solving), more retries, clearer error messages.
- **New look**: dark theme throughout (Options > General > Light theme for the classic look), a big
  "paste any link" bar at the top, refreshed list, progress bars, menus and dialogs.

Not supported (by design): DRM-protected streaming services (Netflix, Prime Video, Disney+, Spotify...).

## Features

- **Fast downloads**: starts with one connection and adds more (up to 32) only while each one makes the
  download faster, splitting the remaining work like IDM. The first connection is reused, not wasted.
  Servers that limit connections are detected and respected instead of hammered.
- **Resume** after pausing, closing, crashing or even upgrading the app.
- **HTTP, HTTPS, FTP and FTPS** (`ftp://user:password@host/file` for logins).
- **Video downloads**: YouTube and 1000+ other sites (via yt-dlp), plus HLS (`.m3u8`) and DASH (`.mpd`)
  streams. Works with both separate audio/video streams (YouTube) and pre-merged single streams (Dailymotion,
  TikTok, X, etc.) with orientation-aware resolution detection (for vertical/portrait 9:16 Shorts and Reels)
  and automatic script/PHP video URL recognition (`view_video.php`, `watch.php`). HLS has a **built-in engine**
  that needs no external tools: it reads the playlist, unpacks Dean Edwards JavaScript-obfuscated players,
  refreshes expired tokens on 403, downloads segments in parallel, decrypts standard AES-128, and writes a
  playable file (with TLS Chrome impersonation fallback). yt-dlp, when present, is used for HLS so per-quality
  selection works; without it the built-in engine downloads the stream. Pick a quality (up to 4K) or audio only
  (MP3/M4A). Direct video streams are fetched with the multi-connection engine, video and audio in parallel;
  fragmented streams fetch 16 pieces at once. Genuine video titles are always preserved.
- **Audio & video converter**: 19 video formats (MP4 H.264/H.265, MKV, AV1, WebM, MOV, M4V, AVI, WMV,
  ASF, FLV, MPG, VOB, TS, 3GP, OGV, MXF, GIF, APNG) and 21 audio formats (MP3, M4A, AAC, ALAC, WAV,
  FLAC, OGG, Opus, WMA, AIFF, AC3, E-AC3, DTS, MP2, AMR, WavPack, TTA, MKA, CAF, AU, M4R). Video to
  audio, audio to video (with a waveform picture), quality and size options, or a lossless container change.
- Queue, categories, speed limiter, scheduler, shut down when done, clipboard monitoring, tray icon.
- **Browser extension** for Chrome, Edge, Brave, Opera and Firefox: takes over browser downloads,
  puts a "Download this video" button on videos that lists every available quality (one click starts
  the download), detects streams playing on a page, and adds "Download with A-Z Downloader" menus.

Video support and the converter use three free, open-source programs (yt-dlp, FFmpeg, Deno). They are
bundled with the installer in the app's `tools` folder, so nothing extra is downloaded or asked for.
**Tools > Components** updates them, and only installs a download that matches the publisher's SHA-256
checksum. Licenses: `tools\THIRD-PARTY-NOTICES.txt`.

Sites that only show videos to signed-in users (Vimeo, Reddit, Instagram...) work through the browser
extension's button, which uses your browser's session. For links pasted into the app, you can let it read
your sign-ins from a browser in **Options > Browser** (Firefox works best; newer Chrome and Edge lock theirs).

## Browser extension

For security reasons, Chromium browsers require extensions loaded from local files to be added via Developer Mode.

You can also view the exact path from within the app at **Tools > Browser integration**.

### Edge
1. Open Edge and navigate to `edge://extensions`.
2. Turn on **Developer mode** (toggle in the bottom-left sidebar).
3. Click **Load unpacked** (top of the page).
4. Paste the following path into the folder picker's address bar and select it:
   ```text
   %LOCALAPPDATA%\Programs\A-Z Downloader\extension\chrome
   ```

### Chrome (also Brave & Opera)
1. Open Chrome and navigate to `chrome://extensions`.
2. Turn on **Developer mode** (toggle switch in the top-right corner).
3. Click **Load unpacked** (top-left button).
4. Paste the following path into the folder picker's address bar and select it:
   ```text
   %LOCALAPPDATA%\Programs\A-Z Downloader\extension\chrome
   ```

The first time the extension contacts the app, A-Z Downloader asks whether to allow it. Click **Yes**; this
happens once per browser. (**Options > Browser > Disconnect browsers** revokes every browser.)

> **Tip:** Once loaded, the extension persists across browser restarts. When updating A-Z Downloader, simply click the **Reload** (refresh) icon on the extension card in `chrome://extensions` or `edge://extensions`.

### Firefox
Regular Firefox only installs add-ons signed by Mozilla. Either:
- Sign `extension\azdownloader-firefox.xpi` as an *unlisted* add-on for free at [addons.mozilla.org](https://addons.mozilla.org),
- Use Firefox Developer Edition / Nightly with `xpinstall.signatures.required = false`, or
- Load it temporarily via `about:debugging` > **This Firefox** > **Load Temporary Add-on** and select `extension\azdownloader-firefox.xpi`.

## Build from source

```bash
powershell -ExecutionPolicy Bypass -File build.ps1 -Test
```

Builds `bin\` (the app, extensions and tools) and `SETUP\AZDownloader-Setup-<version>.exe`, then runs the
engine tests (adaptive connections, connection limits, FTP, resume, retries, speed limit). The build
script automatically checks for and downloads the latest tool executables into `third_party\tools\` if
missing or outdated. Other checks in
`tests\`: `MediaSmoke.cs` (real video downloads), `ConvertSmoke.cs` (every converter format),
`HlsTests.cs` (built-in HLS: plain TS, AES-128, fMP4, master playlist), `HlsReal.cs`, `Bench.cs`.

## Where things are kept

- App and its video tools: `%LOCALAPPDATA%\Programs\A-Z Downloader` (tools in `tools\`)
- Settings and download list: `%LOCALAPPDATA%\AZDownloader`
- Partial downloads: next to the target file as `name.ext.azpart` (videos: in the data folder)

## Security notes

The app listens only on `127.0.0.1`. Requests need a custom header and a local Host, and web pages are
rejected (only the browser extension and the app itself are accepted), so websites can't push downloads.
A browser extension also needs a token the app hands out only after you approve it, so other installed
extensions can't control the app. Browser cookies are only ever sent to the site they belong to.

To sign the app and installer, set `AZDL_SIGN_PFX` (and `AZDL_SIGN_PASSWORD`) or `AZDL_SIGN_THUMBPRINT`
before running `build.ps1`; it uses `signtool` from the Windows SDK.

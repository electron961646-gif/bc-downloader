# Building A-Z Downloader 1.2.0

Automatic: change the version in Program.cs on main and GitHub Actions builds and publishes everything (see README).

Windows (Visual Studio 2022 or .NET SDK 8+):
  1. `dotnet build app/AZDownloader.csproj -c Release`
  2. Make `payload.zip` with: AZDownloader.exe, README.md, extension/ (chrome, firefox, azdownloader-firefox.xpi),
     tools/ (yt-dlp.exe, ffmpeg.exe, ffprobe.exe, deno.exe, GPL-3.0.txt, THIRD-PARTY-NOTICES.txt) and put it in setup/.
  3. `dotnet build setup/AZDownloader-Setup.csproj -c Release`

Linux: `dotnet build app/AZDownloader.csproj -p:NoRefPack=true -p:AutomaticallyUseReferenceAssemblyPackages=false -p:FrameworkPathOverride=/usr/lib/mono/4.8-api/` (needs mono-complete), or build/build-app-linux.sh (Roslyn from the .NET SDK + Mono's 4.8 reference assemblies).

Changes in 1.2.0 (main files): Media.cs (Drive/YouTube detection, cookies, retries, playlists), MediaDownloader.cs
(reliable yt-dlp engine + retries), YtDlpUpdater.cs (auto-update), AddUrlForm.cs (auto-detect, playlists, Drive files),
Theme.cs + MainForm.cs (dark redesign, paste bar), SettingsForm.cs/Settings.cs (new options),
extension/*/background.js (longer timeout, Drive pages).

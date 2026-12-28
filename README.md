<p align="center">
  <img src="Assets/logo.png" width="128" height="128" alt="OcTubeDownloader logo">
</p>

<h1 align="center">OcTubeDownloader</h1>

<p align="center">
  A Windows desktop app for downloading videos and audio using yt-dlp.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/.NET-10-512bd4?style=for-the-badge&logo=dotnet" alt=".NET 10">
  <img src="https://img.shields.io/badge/Platform-Windows-0078d4?style=for-the-badge&logo=windows" alt="Windows">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-yellow.svg?style=for-the-badge" alt="License: MIT"></a>
</p>

Current version: 2.1.1 (set in `OcTubeDownloader.csproj`).

## Screenshots

![Analyze page](Assets/screenshot-analyze.png)

*Analyze page*

![Settings page](Assets/screenshot-settings.png)

*Settings page*

## Features

- Paste a YouTube, Facebook, or generic web video URL. YouTube and Facebook
  have dedicated sources; other URLs use a generic yt-dlp fallback.
- Inspect the formats available for a video before downloading.
- Download in video mode or audio-only mode.
- Choose a container (mp4, mkv, webm) or an audio format (mp3, m4a, opus).
- Playlist support with per-video selection.
- Download queue with pause, resume, cancel, and retry; pending items can
  be reordered, and downloads can run in parallel.
- Download history, with search and re-download from a previous entry.
- Settings for the default download folder, default container and audio
  format, concurrent fragments, parallel downloads, speed limit, clipboard
  auto-detect, minimize-to-tray, and notifications when downloads finish.
- A Windows notification when a download finishes (can be turned off in
  Settings).
- Update yt-dlp from the About page.
- FFmpeg is used to merge separate audio and video streams. `ffmpeg.exe`
  is included in the repository root.

## Recent changes

- Fixed YouTube 403 download failures: updated the bundled yt-dlp, removed
  the `missing_pot` extractor argument, enabled JS runtime detection, and
  added clearer error messages.
- The app now prefers the original audio track over YouTube AI auto-dubs
  when that track is available.
- Added the download queue, download history, settings page, and
  multi-source support (YouTube, Facebook, and a generic yt-dlp source).

## Requirements

- Windows.
- The .NET 10 SDK to build and run from source.
- `yt-dlp.exe` and `ffmpeg.exe` are already in the repository root.
- Some YouTube downloads may need a JavaScript runtime: the app passes
  `--js-runtimes node` when it finds Node.js next to `yt-dlp.exe` or on
  PATH, adding `deno` when Deno is also present.
- No installer is provided.

## Build and run

```bash
git clone https://github.com/Redaessa7/YoutubeDownloader.git
cd YoutubeDownloader
dotnet run
```

## License

Distributed under the MIT License. See [LICENSE](LICENSE) for details.

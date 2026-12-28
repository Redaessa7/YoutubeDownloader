using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OcTubeDownloader.Models;
using OcTubeDownloader.Sources;

namespace OcTubeDownloader.Services;

public static class YtDlpService
{
    public static readonly string YtDlpPath = Path.Combine(AppContext.BaseDirectory, "yt-dlp.exe");
    public static readonly string JsRuntimeArgs = DetectJsRuntimeArgs();

    private static readonly Regex ProgressRegex = new(
        @"\[download\]\s+(?<pct>[\d.]+)%\s+of\s+.*?\s+at\s+(?<spd>\S+)\s+ETA\s+(?<eta>\S+)",
        RegexOptions.Compiled);

    private static readonly Regex PlaylistItemRegex = new(
        @"\[download\] Downloading item (\d+) of (\d+)",
        RegexOptions.Compiled);

    private static readonly Regex DestinationRegex = new(
        @"\[download\] Destination: .+[\\/](?:\d+ - )?(.+?)\.(mp4|webm|mkv|m4a|mp3|opus|flv|mov|aac|wav|flac|ogg|ts)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static void SafeDispatch(Action action)
    {
        var app = System.Windows.Application.Current;
        if (app == null) return;
        var dispatcher = app.Dispatcher;
        if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) return;
        try
        {
            if (dispatcher.CheckAccess())
                action();
            else
                dispatcher.Invoke(action);
        }
        catch (TaskCanceledException) { }
        catch (InvalidOperationException) { }
    }

    public static string FormatDuration(double? seconds)
    {
        if (seconds is null or <= 0) return "";
        var ts = TimeSpan.FromSeconds(seconds.Value);
        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{ts.Minutes}:{ts.Seconds:D2}";
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "N/A";
        double mb = bytes / 1024.0 / 1024.0;
        if (mb >= 1024) return $"{mb / 1024.0:F2} GB";
        return $"{mb:F1} MB";
    }

    public static string BuildDownloadArgs(QueueItem item, AppSettings settings)
    {
        var source = MediaSourceRegistry.Resolve(item.Url);
        int fragments = Math.Clamp(settings.ConcurrentFragments, 1, 16);
        string speedArg = string.IsNullOrWhiteSpace(settings.SpeedLimit)
            ? ""
            : $"--limit-rate {settings.SpeedLimit} ";

        string audioMode = source.PreferOriginalAudioNote
            ? (item.AudioHighQuality ? "(ba[format_note*=original]/bestaudio)" : "(wa[format_note*=original]/worstaudio)")
            : (item.AudioHighQuality ? "bestaudio" : "worstaudio");

        string jsArgs = source.RequiresJsRuntime && !string.IsNullOrWhiteSpace(JsRuntimeArgs)
            ? $"{JsRuntimeArgs} "
            : "";

        string extraArgs = source.GetExtraDownloadArgs(item.Url);
        if (!string.IsNullOrWhiteSpace(extraArgs))
            extraArgs += " ";

        string formatPart;
        if (item.IsAudioOnly)
        {
            string audioQuality = item.AudioHighQuality ? "0" : "5";
            string audioFmt = string.IsNullOrWhiteSpace(item.Container) ? settings.DefaultAudioFormat : item.Container;
            formatPart = $"-f \"{audioMode}/bestaudio\" -x --audio-format {audioFmt} --audio-quality {audioQuality} ";
        }
        else if (item.IsPlaylist)
        {
            string qFilter = string.IsNullOrWhiteSpace(item.FormatId) ? "bestvideo" : item.FormatId;
            string container = string.IsNullOrWhiteSpace(item.Container) ? settings.DefaultContainer : item.Container;
            formatPart = $"-f \"{qFilter}+{audioMode}/{qFilter}/b\" --merge-output-format {container} ";
        }
        else
        {
            string container = string.IsNullOrWhiteSpace(item.Container) ? settings.DefaultContainer : item.Container;
            formatPart = $"-f \"{item.FormatId}+{audioMode}/{item.FormatId}/b\" --merge-output-format {container} ";
        }

        string playlistPart = "";
        if (item.IsPlaylist)
        {
            string archivePath = AppDataService.GetArchiveFilePath(item.Id);
            playlistPart += $"--ignore-errors --download-archive \"{archivePath}\" ";
            if (item.PlaylistEntries.Count > 0 && item.PlaylistEntries.Any(e => e.Status == "Done"))
            {
                var remainingIndices = item.PlaylistEntries
                    .Where(e => e.Status != "Done")
                    .Select(e => e.Index)
                    .ToList();
                if (remainingIndices.Count > 0)
                    playlistPart += $"--playlist-items {string.Join(",", remainingIndices)} ";
            }
            else if (!string.IsNullOrWhiteSpace(item.PlaylistItemsArg))
            {
                playlistPart += $"--playlist-items {item.PlaylistItemsArg} ";
            }
        }
        else
        {
            playlistPart = "--no-playlist ";
        }

        string outputTarget = item.IsPlaylist
            ? Path.Combine(item.OutputPath, "%(playlist_index)s - %(title)s.%(ext)s")
            : item.OutputPath;

        string ffmpegDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        return $"{formatPart}"
             + $"--continue "
             + $"--retries 10 --fragment-retries 10 --retry-sleep 2 "
             + $"--concurrent-fragments {fragments} "
             + speedArg
             + jsArgs
             + extraArgs
             + $"--newline --ffmpeg-location \"{ffmpegDir}\" "
             + playlistPart
             + $"-o \"{outputTarget}\" \"{item.Url}\"";
    }

    public static string BuildSingleEntryArgs(QueueItem item, QueuePlaylistEntry entry, AppSettings settings)
    {
        var source = MediaSourceRegistry.Resolve(entry.Url);
        int fragments = Math.Clamp(settings.ConcurrentFragments, 1, 16);
        string speedArg = string.IsNullOrWhiteSpace(settings.SpeedLimit)
            ? ""
            : $"--limit-rate {settings.SpeedLimit} ";

        string audioMode = source.PreferOriginalAudioNote
            ? (item.AudioHighQuality ? "(ba[format_note*=original]/bestaudio)" : "(wa[format_note*=original]/worstaudio)")
            : (item.AudioHighQuality ? "bestaudio" : "worstaudio");

        string jsArgs = source.RequiresJsRuntime && !string.IsNullOrWhiteSpace(JsRuntimeArgs)
            ? $"{JsRuntimeArgs} "
            : "";

        string extraArgs = source.GetExtraDownloadArgs(entry.Url);
        if (!string.IsNullOrWhiteSpace(extraArgs))
            extraArgs += " ";

        string formatPart;
        if (item.IsAudioOnly)
        {
            string audioQuality = item.AudioHighQuality ? "0" : "5";
            string audioFmt = string.IsNullOrWhiteSpace(item.Container) ? settings.DefaultAudioFormat : item.Container;
            formatPart = $"-f \"{audioMode}/bestaudio\" -x --audio-format {audioFmt} --audio-quality {audioQuality} ";
        }
        else
        {
            string qFilter = string.IsNullOrWhiteSpace(item.FormatId) ? "bestvideo" : item.FormatId;
            string container = string.IsNullOrWhiteSpace(item.Container) ? settings.DefaultContainer : item.Container;
            formatPart = $"-f \"{qFilter}+{audioMode}/{qFilter}/b\" --merge-output-format {container} ";
        }

        string indexPrefix = item.TotalVideos >= 100
            ? $"{entry.Index:D3}"
            : $"{entry.Index:D2}";
        string outputTarget = Path.Combine(item.OutputPath, $"{indexPrefix} - %(title)s.%(ext)s");
        string ffmpegDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        return $"{formatPart}"
             + $"--no-playlist "
             + $"--continue "
             + $"--retries 10 --fragment-retries 10 --retry-sleep 2 "
             + $"--concurrent-fragments {fragments} "
             + speedArg
             + jsArgs
             + extraArgs
             + $"--newline --ffmpeg-location \"{ffmpegDir}\" "
             + $"-o \"{outputTarget}\" \"{entry.Url}\"";
    }

    public static async Task<(bool Success, bool Cancelled, List<string> Errors)> ExecutePlaylistEntryAsync(
        QueueItem item,
        QueuePlaylistEntry entry,
        int completedCountBeforeEntry,
        CancellationToken token)
    {
        var settings = AppDataService.Settings;
        if (!string.IsNullOrWhiteSpace(item.OutputPath))
        {
            try { Directory.CreateDirectory(item.OutputPath); } catch { }
        }

        string args = BuildSingleEntryArgs(item, entry, settings);
        var startInfo = new ProcessStartInfo
        {
            FileName = YtDlpPath,
            Arguments = args,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8
        };

        var errors = new List<string>();
        int exitCode = -1;
        int total = Math.Max(1, item.TotalVideos);

        try
        {
            await Task.Run(() =>
            {
                using var process = new Process { StartInfo = startInfo };

                using (token.Register(() =>
                {
                    try
                    {
                        if (!process.HasExited)
                            process.Kill(entireProcessTree: true);
                    }
                    catch { /* ignore */ }
                }))
                {
                    void HandleLine(string? line, bool isError)
                    {
                        if (string.IsNullOrEmpty(line)) return;
                        if (isError)
                        {
                            lock (errors) errors.Add(line);
                        }

                        var progMatch = ProgressRegex.Match(line);
                        if (progMatch.Success && double.TryParse(
                            progMatch.Groups["pct"].Value,
                            NumberStyles.Any,
                            CultureInfo.InvariantCulture,
                            out double pct))
                        {
                            double overall = Math.Clamp((completedCountBeforeEntry + pct / 100.0) / total * 100.0, 0, 100);
                            string spd = progMatch.Groups["spd"].Value;
                            string eta = $"ETA {progMatch.Groups["eta"].Value}";

                            SafeDispatch(() =>
                            {
                                item.CurrentVideoProgress = pct;
                                item.Progress = overall;
                                item.Speed = spd;
                                item.Eta = eta;
                                item.Status = "Downloading";
                            });
                        }
                        else if (line.Contains("[Merger]") || line.Contains("[ExtractAudio]"))
                        {
                            SafeDispatch(() =>
                                item.Status = line.Contains("[ExtractAudio]") ? "Converting Audio" : "Merging");
                        }
                    }

                    process.OutputDataReceived += (_, ev) => HandleLine(ev.Data, false);
                    process.ErrorDataReceived  += (_, ev) => HandleLine(ev.Data, true);

                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    process.WaitForExit();
                    exitCode = process.ExitCode;
                }
            }, token);
        }
        catch (OperationCanceledException)
        {
            return (false, true, errors);
        }

        if (token.IsCancellationRequested)
            return (false, true, errors);

        bool ok = exitCode == 0;
        return (ok, false, errors);
    }

    public static async Task<(bool Success, bool Cancelled, List<string> Errors)> ExecuteDownloadAsync(
        QueueItem item,
        CancellationToken token,
        Action<string>? onStatus = null,
        Action<int, int, string?>? onPlaylistItem = null,
        Action<double>? onVideoProgress = null)
    {
        var settings = AppDataService.Settings;
        if (item.IsPlaylist && !string.IsNullOrWhiteSpace(item.OutputPath))
        {
            try { Directory.CreateDirectory(item.OutputPath); } catch { }
        }
        string args = BuildDownloadArgs(item, settings);

        var startInfo = new ProcessStartInfo
        {
            FileName = YtDlpPath,
            Arguments = args,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8
        };

        var errors = new List<string>();
        int exitCode = -1;
        int currentIdx = 1;
        int total = Math.Max(1, item.TotalVideos);

        try
        {
            await Task.Run(() =>
            {
                using var process = new Process { StartInfo = startInfo };

                using (token.Register(() =>
                {
                    try
                    {
                        if (!process.HasExited)
                            process.Kill(entireProcessTree: true);
                    }
                    catch { /* ignore */ }
                }))
                {
                    void HandleLine(string? line, bool isError)
                    {
                        if (string.IsNullOrEmpty(line)) return;
                        if (isError)
                        {
                            lock (errors) errors.Add(line);
                        }

                        if (item.IsPlaylist)
                        {
                            var plMatch = PlaylistItemRegex.Match(line);
                            if (plMatch.Success)
                            {
                                currentIdx = int.Parse(plMatch.Groups[1].Value);
                                total = int.Parse(plMatch.Groups[2].Value);
                                SafeDispatch(() =>
                                {
                                    item.TotalVideos = total;
                                    item.CurrentVideoIndex = currentIdx;
                                    item.CurrentVideoProgress = 0;

                                    if (currentIdx - 1 >= 0 && currentIdx - 1 < item.PlaylistEntries.Count &&
                                        item.PlaylistEntries[currentIdx - 1].Status != "Done")
                                    {
                                        item.PlaylistEntries[currentIdx - 1].Status = "Downloading";
                                    }
                                });
                                onPlaylistItem?.Invoke(currentIdx, total, null);
                            }

                            var destMatch = DestinationRegex.Match(line);
                            if (destMatch.Success)
                            {
                                string vTitle = destMatch.Groups[1].Value;
                                SafeDispatch(() =>
                                {
                                    item.CurrentVideoTitle = vTitle;
                                });
                                onPlaylistItem?.Invoke(currentIdx, total, vTitle);
                            }
                        }

                        var progMatch = ProgressRegex.Match(line);
                        if (progMatch.Success && double.TryParse(
                            progMatch.Groups["pct"].Value,
                            NumberStyles.Any,
                            CultureInfo.InvariantCulture,
                            out double pct))
                        {
                            onVideoProgress?.Invoke(pct);
                            double overall = item.IsPlaylist
                                ? Math.Clamp((item.CompletedVideos + pct / 100.0) / total * 100.0, 0, 100)
                                : pct;

                            string spd = progMatch.Groups["spd"].Value;
                            string eta = $"ETA {progMatch.Groups["eta"].Value}";

                            SafeDispatch(() =>
                            {
                                item.CurrentVideoProgress = pct;
                                item.Progress = overall;
                                item.Speed = spd;
                                item.Eta = eta;
                                item.Status = "Downloading";
                            });
                            onStatus?.Invoke("Downloading…");
                        }
                        else if (line.Contains("[Merger]") || line.Contains("[ExtractAudio]"))
                        {
                            SafeDispatch(() =>
                                item.Status = line.Contains("[ExtractAudio]") ? "Converting Audio" : "Merging");
                            onStatus?.Invoke(line.Contains("[ExtractAudio]") ? "Converting Audio…" : "Merging Video & Audio…");
                        }
                        else if (line.Contains("has already been recorded in the archive", StringComparison.OrdinalIgnoreCase))
                        {
                            if (item.IsPlaylist)
                            {
                                SafeDispatch(() =>
                                {
                                    if (currentIdx - 1 >= 0 && currentIdx - 1 < item.PlaylistEntries.Count)
                                        item.PlaylistEntries[currentIdx - 1].Status = "Done";
                                    item.CompletedVideos = item.PlaylistEntries.Count > 0
                                        ? item.PlaylistEntries.Count(e => e.Status == "Done")
                                        : Math.Max(item.CompletedVideos, currentIdx);
                                    if (total > 0)
                                        item.Progress = Math.Max(item.Progress, (double)item.CompletedVideos / total * 100.0);
                                });
                            }
                        }
                        else if (line.Contains("[download] 100%"))
                        {
                            onVideoProgress?.Invoke(100);
                        }
                    }

                    process.OutputDataReceived += (_, ev) => HandleLine(ev.Data, false);
                    process.ErrorDataReceived  += (_, ev) => HandleLine(ev.Data, true);

                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    process.WaitForExit();
                    exitCode = process.ExitCode;
                }
            }, token);
        }
        catch (OperationCanceledException)
        {
            return (false, true, errors);
        }

        if (token.IsCancellationRequested)
            return (false, true, errors);

        bool hasOutput = item.IsPlaylist
            ? Directory.Exists(item.OutputPath) && Directory.EnumerateFiles(item.OutputPath).Any()
            : File.Exists(item.OutputPath);

        bool ok = item.IsPlaylist
            ? exitCode == 0
            : (exitCode == 0 && hasOutput);

        return (ok, false, errors);
    }

    public static string FriendlyHint(string output)
    {
        if (output.Contains("JavaScript runtime", StringComparison.OrdinalIgnoreCase))
            return "\n\nFix: install Deno (recommended) or Node.js 22+, "
                 + "or place deno.exe next to yt-dlp.exe, then retry.";
        if (output.Contains("403", StringComparison.OrdinalIgnoreCase))
            return "\n\nThis usually means the video format needs a fresh "
                 + "yt-dlp (App Info → Update) or a JS runtime (see above).";
        if (output.Contains("not available", StringComparison.OrdinalIgnoreCase))
            return "\n\nThe selected format is gone — press Analyze again to "
                 + "refresh the quality list.";
        return "";
    }

    private static string DetectJsRuntimeArgs()
    {
        bool hasDeno = FindExecutable("deno.exe");
        bool hasNode = FindExecutable("node.exe");
        if (hasDeno && hasNode) return "--js-runtimes deno,node";
        if (hasNode)            return "--js-runtimes node";
        return "";
    }

    private static bool FindExecutable(string fileName)
    {
        if (File.Exists(Path.Combine(AppContext.BaseDirectory, fileName)))
            return true;

        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(pathEnv)) return false;
        return pathEnv.Split(Path.PathSeparator)
            .Any(dir =>
            {
                try { return File.Exists(Path.Combine(dir.Trim('"'), fileName)); }
                catch { return false; }
            });
    }
}

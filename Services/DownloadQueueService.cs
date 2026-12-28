using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using OcTubeDownloader.Models;

namespace OcTubeDownloader.Services;

public static class DownloadQueueService
{
    private static readonly ConcurrentDictionary<string, CancellationTokenSource> ActiveTokens = new();
    private static readonly ConcurrentDictionary<string, Task> ActiveTasks = new();
    private static readonly ConcurrentDictionary<string, bool> PausedIds = new();
    private static readonly object DispatchLock = new();
    private static bool _isDispatching;
    private static volatile bool _isShuttingDown;

    public static ObservableCollection<QueueItem> Items { get; } = new();

    static DownloadQueueService()
    {
        foreach (var item in AppDataService.LoadQueue())
            Items.Add(item);
    }

    public static int PendingCount =>
        Items.Count(x => x.Status is "Pending" or "Downloading" or "Merging" or "Converting Audio");

    public static event Action? QueueUpdated;

    public static void Enqueue(QueueItem item, bool autoStart = true)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            Items.Add(item);
            AppDataService.SaveQueue(Items);
            QueueUpdated?.Invoke();
        });

        if (autoStart)
            PumpQueue();
    }

    public static void PumpQueue()
    {
        if (_isShuttingDown) return;
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) return;

        void DispatchOnUi()
        {
            if (_isShuttingDown) return;
            lock (DispatchLock)
            {
                if (_isDispatching) return;
                _isDispatching = true;
            }

            try
            {
                int maxConcurrent = Math.Clamp(AppDataService.Settings.MaxConcurrentDownloads, 1, 4);

                while (!_isShuttingDown && ActiveTokens.Count < maxConcurrent)
                {
                    var next = Items.FirstOrDefault(x => x.Status == "Pending");
                    if (next == null) break;

                    var cts = new CancellationTokenSource();
                    if (!ActiveTokens.TryAdd(next.Id, cts))
                    {
                        cts.Dispose();
                        continue;
                    }

                    next.Status = "Downloading";
                    next.Speed = "";
                    next.Eta = "";
                    QueueUpdated?.Invoke();

                    var task = RunItemAsync(next, cts);
                    ActiveTasks[next.Id] = task;
                }
            }
            finally
            {
                lock (DispatchLock)
                {
                    _isDispatching = false;
                }
            }
        }

        if (dispatcher.CheckAccess())
            DispatchOnUi();
        else
            dispatcher.BeginInvoke(DispatchOnUi);
    }

    private static async Task RunItemAsync(QueueItem item, CancellationTokenSource cts)
    {
        try
        {
            bool usePerEntry = item.IsPlaylist
                && item.PlaylistEntries.Count > 0
                && item.PlaylistEntries.All(e => !string.IsNullOrWhiteSpace(e.Url));

            bool ok;
            bool cancelled;
            List<string> errors = new();

            if (usePerEntry)
            {
                (ok, cancelled, errors) = await RunPlaylistEntriesAsync(item, cts.Token);
            }
            else
            {
                (ok, cancelled, errors) = await YtDlpService.ExecuteDownloadAsync(item, cts.Token);
            }

            YtDlpService.SafeDispatch(() =>
            {
                bool wasPaused = PausedIds.TryRemove(item.Id, out _) || _isShuttingDown;

                if (cancelled && wasPaused)
                {
                    item.Status = "Paused";
                    item.Speed = "";
                    item.Eta = "Paused";
                    foreach (var entry in item.PlaylistEntries.Where(e => e.Status == "Downloading"))
                        entry.Status = "Paused";
                    if (item.IsPlaylist && item.PlaylistEntries.Count > 0)
                    {
                        item.CompletedVideos = item.PlaylistEntries.Count(e => e.Status == "Done");
                        item.Progress = item.TotalVideos > 0
                            ? (double)item.CompletedVideos / item.TotalVideos * 100.0
                            : item.Progress;
                    }
                    AppDataService.SaveQueue(Items);
                    QueueUpdated?.Invoke();
                    return;
                }

                if (cancelled)
                {
                    item.Status = "Cancelled";
                    item.Speed = "";
                    item.Eta = "";
                    foreach (var entry in item.PlaylistEntries.Where(e => e.Status == "Downloading"))
                        entry.Status = "Cancelled";
                }
                else if (usePerEntry)
                {
                    int total = item.PlaylistEntries.Count;
                    int done = item.PlaylistEntries.Count(e => e.Status == "Done");
                    int failed = item.PlaylistEntries.Count(e => e.Status == "Failed");
                    item.CompletedVideos = done;
                    item.TotalVideos = total;
                    item.Speed = "";

                    if (done == total && total > 0)
                    {
                        item.Status = "Completed";
                        item.Progress = 100;
                        item.CurrentVideoProgress = 100;
                        item.ErrorMessage = "";
                        item.Eta = "Done";
                        NotificationService.ShowNotification("Download Complete", item.Title, ToolTipIcon.Info);
                    }
                    else if (done > 0 && failed > 0)
                    {
                        item.Status = "Partial";
                        item.Progress = total > 0 ? (double)done / total * 100.0 : 0;
                        item.Eta = "";
                        item.ErrorMessage = $"{done}/{total} videos downloaded, {failed} failed";
                        NotificationService.ShowNotification("Playlist Partially Downloaded", $"{item.Title} ({done}/{total})", ToolTipIcon.Warning);
                    }
                    else
                    {
                        item.Status = "Failed";
                        item.Progress = total > 0 ? (double)done / total * 100.0 : 0;
                        item.Eta = "";
                        var realErrors = errors.Where(e => e.Contains("ERROR:", StringComparison.OrdinalIgnoreCase)).ToList();
                        var tail = realErrors.Count > 0 ? realErrors.TakeLast(3) : errors.TakeLast(3);
                        item.ErrorMessage = string.Join(" | ", tail);
                        NotificationService.ShowNotification("Download Failed", item.Title, ToolTipIcon.Error);
                    }
                }
                else if (ok)
                {
                    item.Status = "Completed";
                    item.Progress = 100;
                    item.CurrentVideoProgress = 100;
                    if (item.IsPlaylist)
                    {
                        item.CompletedVideos = item.TotalVideos;
                        foreach (var entry in item.PlaylistEntries)
                            entry.Status = "Done";
                    }
                    item.ErrorMessage = "";
                    item.Speed = "";
                    item.Eta = "Done";
                    NotificationService.ShowNotification("Download Complete", item.Title, ToolTipIcon.Info);
                }
                else
                {
                    item.Status = "Failed";
                    item.Speed = "";
                    item.Eta = "";
                    var realErrors = errors.Where(e => e.Contains("ERROR:", StringComparison.OrdinalIgnoreCase)).ToList();
                    var tail = realErrors.Count > 0 ? realErrors.TakeLast(3) : errors.TakeLast(3);
                    item.ErrorMessage = string.Join(" | ", tail);
                    foreach (var entry in item.PlaylistEntries.Where(e => e.Status == "Downloading"))
                        entry.Status = "Failed";
                    NotificationService.ShowNotification("Download Failed", item.Title, ToolTipIcon.Error);
                }

                AppDataService.AddHistoryItem(new DownloadHistoryItem
                {
                    Title = nextTitleOrFallback(item),
                    Channel = item.Channel,
                    Url = item.Url,
                    FilePath = item.OutputPath,
                    FormatSummary = item.FormatDisplay,
                    IsPlaylist = item.IsPlaylist,
                    Status = item.Status,
                    Timestamp = DateTime.Now
                });

                AppDataService.SaveQueue(Items);
                QueueUpdated?.Invoke();
            });

            static string nextTitleOrFallback(QueueItem q)
                => string.IsNullOrWhiteSpace(q.Title) ? q.Url : q.Title;
        }
        finally
        {
            ActiveTokens.TryRemove(item.Id, out _);
            ActiveTasks.TryRemove(item.Id, out _);
            cts.Dispose();
            if (!_isShuttingDown)
                PumpQueue();
        }
    }

    private static async Task<(bool Success, bool Cancelled, List<string> Errors)> RunPlaylistEntriesAsync(
        QueueItem item,
        CancellationToken token)
    {
        var allErrors = new List<string>();
        var entries = item.PlaylistEntries.ToList();
        int total = entries.Count;

        YtDlpService.SafeDispatch(() =>
        {
            item.TotalVideos = total;
            item.CompletedVideos = entries.Count(e => e.Status == "Done");
            item.Progress = total > 0 ? (double)item.CompletedVideos / total * 100.0 : 0;
        });

        for (int i = 0; i < entries.Count; i++)
        {
            if (token.IsCancellationRequested)
                return (false, true, allErrors);

            var entry = entries[i];
            if (entry.Status == "Done")
                continue;

            int completedBefore = entries.Count(e => e.Status == "Done");
            YtDlpService.SafeDispatch(() =>
            {
                entry.Status = "Downloading";
                entry.ErrorMessage = "";
                item.CurrentVideoIndex = entry.Index;
                item.CurrentVideoTitle = entry.Title;
                item.CurrentVideoProgress = 0;
                item.Status = "Downloading";
                item.CompletedVideos = completedBefore;
                item.Progress = total > 0 ? (double)completedBefore / total * 100.0 : 0;
            });

            var (ok, cancelled, entryErrors) = await YtDlpService.ExecutePlaylistEntryAsync(
                item, entry, completedBefore, token);

            if (cancelled)
            {
                return (false, true, allErrors);
            }

            if (!ok && !IsPermanentVideoUnavailable(entryErrors))
            {
                // Auto-retry transient/resume errors on the same .part file (never deleting downloaded bytes)
                for (int attempt = 1; attempt <= 2 && !ok; attempt++)
                {
                    if (token.IsCancellationRequested)
                        return (false, true, allErrors);

                    YtDlpService.SafeDispatch(() =>
                    {
                        item.Eta = $"Retrying ({attempt}/2)…";
                        item.Speed = "";
                    });

                    try { await Task.Delay(2000, token); }
                    catch (OperationCanceledException) { return (false, true, allErrors); }

                    (ok, cancelled, entryErrors) = await YtDlpService.ExecutePlaylistEntryAsync(
                        item, entry, completedBefore, token);

                    if (cancelled)
                        return (false, true, allErrors);
                }
            }

            if (ok)
            {
                YtDlpService.SafeDispatch(() =>
                {
                    entry.Status = "Done";
                    entry.ErrorMessage = "";
                    item.CurrentVideoProgress = 100;
                    int doneNow = entries.Count(e => e.Status == "Done");
                    item.CompletedVideos = doneNow;
                    item.Progress = total > 0 ? (double)doneNow / total * 100.0 : 100;
                    AppDataService.SaveQueue(Items);
                    QueueUpdated?.Invoke();
                });
            }
            else
            {
                var realErrors = entryErrors.Where(e => e.Contains("ERROR:", StringComparison.OrdinalIgnoreCase)).ToList();
                var tail = realErrors.Count > 0 ? realErrors.TakeLast(2) : entryErrors.TakeLast(2);
                string errText = string.Join(" | ", tail);
                if (string.IsNullOrWhiteSpace(errText))
                    errText = "Download failed. Resume or Retry to continue from .part file.";
                allErrors.AddRange(tail.Any() ? tail : new[] { errText });

                YtDlpService.SafeDispatch(() =>
                {
                    entry.Status = "Failed";
                    entry.ErrorMessage = errText;
                    AppDataService.SaveQueue(Items);
                    QueueUpdated?.Invoke();
                });

                // Only skip to the next video if this video is permanently unavailable;
                // otherwise stop here so we don't jump past a failed video on weak internet.
                if (!IsPermanentVideoUnavailable(entryErrors))
                    break;
            }
        }

        bool allDone = entries.All(e => e.Status == "Done");
        return (allDone, false, allErrors);
    }

    private static bool IsPermanentVideoUnavailable(List<string> errors)
    {
        return errors.Any(e =>
            e.Contains("Private video", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("Video unavailable", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("This video has been removed", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("members-only", StringComparison.OrdinalIgnoreCase));
    }

    public static void PauseAllOnExit()
    {
        if (_isShuttingDown) return;
        _isShuttingDown = true;

        foreach (var kvp in ActiveTokens.ToArray())
        {
            PausedIds[kvp.Key] = true;
            try { kvp.Value.Cancel(); } catch { }
        }

        YtDlpService.SafeDispatch(() =>
        {
            foreach (var item in Items)
            {
                if (item.Status is "Downloading" or "Merging" or "Converting Audio")
                {
                    item.Status = "Paused";
                    item.Speed = "";
                    item.Eta = "Paused";
                    foreach (var entry in item.PlaylistEntries.Where(e => e.Status == "Downloading"))
                        entry.Status = "Paused";
                }
            }
            AppDataService.SaveQueue(Items);
        });
    }

    public static void PauseItem(QueueItem item)
    {
        if (ActiveTokens.TryGetValue(item.Id, out var cts))
        {
            PausedIds[item.Id] = true;
            cts.Cancel();
        }
        else if (item.Status == "Pending")
        {
            item.Status = "Paused";
            item.Eta = "Paused";
            AppDataService.SaveQueue(Items);
            QueueUpdated?.Invoke();
        }
    }

    public static void ResumeItem(QueueItem item)
    {
        if (item.Status != "Paused") return;
        YtDlpService.SafeDispatch(() =>
        {
            item.Status = "Pending";
            item.Eta = "";
            item.ErrorMessage = "";
            foreach (var entry in item.PlaylistEntries.Where(e => e.Status is "Paused" or "Failed"))
            {
                entry.Status = "Pending";
                entry.ErrorMessage = "";
            }
            if (item.IsPlaylist && item.PlaylistEntries.Count > 0)
            {
                item.CompletedVideos = item.PlaylistEntries.Count(e => e.Status == "Done");
                item.Progress = item.TotalVideos > 0
                    ? (double)item.CompletedVideos / item.TotalVideos * 100.0
                    : 0;
            }
            AppDataService.SaveQueue(Items);
            QueueUpdated?.Invoke();
        });
        PumpQueue();
    }

    public static void CancelItem(QueueItem item)
    {
        PausedIds.TryRemove(item.Id, out _);
        if (ActiveTokens.TryGetValue(item.Id, out var cts))
        {
            cts.Cancel();
        }
        else if (item.Status is "Pending" or "Paused")
        {
            item.Status = "Cancelled";
            item.Speed = "";
            item.Eta = "";
            AppDataService.SaveQueue(Items);
            QueueUpdated?.Invoke();
        }
    }

    public static void StopAll()
    {
        foreach (var kvp in ActiveTokens.ToArray())
            kvp.Value.Cancel();

        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            foreach (var item in Items.Where(x => x.Status is "Pending" or "Paused"))
                item.Status = "Cancelled";
            AppDataService.SaveQueue(Items);
            QueueUpdated?.Invoke();
        });
    }

    public static void RetryItem(QueueItem item)
    {
        if (!item.CanRetry) return;
        YtDlpService.SafeDispatch(() =>
        {
            item.Status = "Pending";
            item.CurrentVideoProgress = 0;
            item.CurrentVideoIndex = 0;
            item.CurrentVideoTitle = "";
            item.ErrorMessage = "";

            if (item.IsPlaylist && item.PlaylistEntries.Count > 0)
            {
                int doneCount = item.PlaylistEntries.Count(e => e.Status == "Done");
                if (doneCount > 0 && doneCount < item.PlaylistEntries.Count)
                {
                    // Resume only unfinished entries, keeping already-Done videos intact
                    foreach (var entry in item.PlaylistEntries.Where(e => e.Status != "Done"))
                    {
                        entry.Status = "Pending";
                        entry.ErrorMessage = "";
                    }
                    item.CompletedVideos = doneCount;
                    item.Progress = item.TotalVideos > 0
                        ? (double)doneCount / item.TotalVideos * 100.0
                        : 0;
                }
                else
                {
                    // Full restart
                    item.Progress = 0;
                    item.CompletedVideos = 0;
                    AppDataService.DeleteArchiveFile(item.Id);
                    foreach (var entry in item.PlaylistEntries)
                    {
                        entry.Status = "Pending";
                        entry.ErrorMessage = "";
                    }
                }
            }
            else
            {
                item.Progress = 0;
                item.CompletedVideos = 0;
                if (item.IsPlaylist) AppDataService.DeleteArchiveFile(item.Id);
                foreach (var entry in item.PlaylistEntries)
                    entry.Status = "Pending";
            }

            AppDataService.SaveQueue(Items);
            QueueUpdated?.Invoke();
        });
        PumpQueue();
    }

    public static void MoveUp(QueueItem item)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            int idx = Items.IndexOf(item);
            if (idx > 0)
            {
                Items.Move(idx, idx - 1);
                AppDataService.SaveQueue(Items);
                QueueUpdated?.Invoke();
            }
        });
    }

    public static void MoveDown(QueueItem item)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            int idx = Items.IndexOf(item);
            if (idx >= 0 && idx < Items.Count - 1)
            {
                Items.Move(idx, idx + 1);
                AppDataService.SaveQueue(Items);
                QueueUpdated?.Invoke();
            }
        });
    }

    public static void MoveToTop(QueueItem item)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            int idx = Items.IndexOf(item);
            if (idx > 0)
            {
                Items.Move(idx, 0);
                AppDataService.SaveQueue(Items);
                QueueUpdated?.Invoke();
            }
        });
    }

    public static void RemoveItem(QueueItem item)
    {
        if (ActiveTokens.TryGetValue(item.Id, out var cts))
            cts.Cancel();

        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            Items.Remove(item);
            if (item.IsPlaylist) AppDataService.DeleteArchiveFile(item.Id);
            AppDataService.SaveQueue(Items);
            QueueUpdated?.Invoke();
        });
    }

    public static void ClearFinished()
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            var finished = Items.Where(x => x.Status is "Completed" or "Failed" or "Cancelled").ToList();
            foreach (var item in finished)
            {
                Items.Remove(item);
                if (item.IsPlaylist) AppDataService.DeleteArchiveFile(item.Id);
            }
            AppDataService.SaveQueue(Items);
            QueueUpdated?.Invoke();
        });
    }
}

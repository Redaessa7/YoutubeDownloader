using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using OcTubeDownloader.Models;

namespace OcTubeDownloader.Services;

public static class AppDataService
{
    private static readonly string DataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OcTubeDownloader");

    private static readonly string SettingsPath = Path.Combine(DataDir, "settings.json");
    private static readonly string HistoryPath  = Path.Combine(DataDir, "history.json");
    private static readonly string QueuePath    = Path.Combine(DataDir, "queue.json");
    private static readonly string ArchivesDir  = Path.Combine(DataDir, "archives");

    private static readonly object FileLock = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string CrashLogPath => Path.Combine(DataDir, "crash.log");

    public static AppSettings Settings { get; private set; } = LoadSettings();
    public static ObservableCollection<DownloadHistoryItem> History { get; } = LoadHistory();

    private static void WriteTextAtomic(string targetPath, string content)
    {
        lock (FileLock)
        {
            Directory.CreateDirectory(DataDir);
            string tmpPath = targetPath + ".tmp";
            File.WriteAllText(tmpPath, content);
            File.Move(tmpPath, targetPath, overwrite: true);
        }
    }

    public static void SaveSettings()
    {
        try
        {
            string json = JsonSerializer.Serialize(Settings, JsonOptions);
            WriteTextAtomic(SettingsPath, json);
        }
        catch { /* ignore persistence errors */ }
    }

    public static void ResetSettings()
    {
        Settings = new AppSettings();
        SaveSettings();
    }

    public static void AddHistoryItem(DownloadHistoryItem item)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            History.Insert(0, item);
            if (History.Count > 200)
                History.RemoveAt(History.Count - 1);
        });
        SaveHistory();
    }

    public static void RemoveHistoryItem(DownloadHistoryItem item)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() => History.Remove(item));
        SaveHistory();
    }

    public static void ClearHistory()
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() => History.Clear());
        SaveHistory();
    }

    public static string GetArchiveFilePath(string queueItemId)
    {
        Directory.CreateDirectory(ArchivesDir);
        return Path.Combine(ArchivesDir, $"{queueItemId}.txt");
    }

    public static void DeleteArchiveFile(string queueItemId)
    {
        try
        {
            string path = Path.Combine(ArchivesDir, $"{queueItemId}.txt");
            if (File.Exists(path)) File.Delete(path);
        }
        catch { /* ignore */ }
    }

    public static List<QueueItem> LoadQueue()
    {
        try
        {
            if (File.Exists(QueuePath))
            {
                string json = File.ReadAllText(QueuePath);
                var list = JsonSerializer.Deserialize<List<QueueItem>>(json);
                if (list != null)
                {
                    foreach (var item in list)
                    {
                        if (item.Status is "Downloading" or "Merging" or "Converting Audio")
                        {
                            item.Status = "Paused";
                            item.Speed = "";
                            item.Eta = "Paused";
                            foreach (var entry in item.PlaylistEntries)
                            {
                                if (entry.Status == "Downloading")
                                    entry.Status = "Paused";
                            }
                        }
                    }
                    return list;
                }
            }
        }
        catch { /* fallback */ }
        return new List<QueueItem>();
    }

    public static void SaveQueue(IEnumerable<QueueItem> items)
    {
        try
        {
            var snapshot = items.ToList();
            string json = JsonSerializer.Serialize(snapshot, JsonOptions);
            WriteTextAtomic(QueuePath, json);
        }
        catch { /* ignore */ }
    }

    private static AppSettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                string json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch { /* fallback to defaults */ }

        return new AppSettings
        {
            DefaultDownloadFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)
        };
    }

    private static ObservableCollection<DownloadHistoryItem> LoadHistory()
    {
        try
        {
            if (File.Exists(HistoryPath))
            {
                string json = File.ReadAllText(HistoryPath);
                var list = JsonSerializer.Deserialize<List<DownloadHistoryItem>>(json);
                if (list != null)
                    return new ObservableCollection<DownloadHistoryItem>(list);
            }
        }
        catch { /* fallback */ }
        return new ObservableCollection<DownloadHistoryItem>();
    }

    private static void SaveHistory()
    {
        try
        {
            var snapshot = History.ToList();
            string json = JsonSerializer.Serialize(snapshot, JsonOptions);
            WriteTextAtomic(HistoryPath, json);
        }
        catch { /* ignore */ }
    }

    public static void LogCrash(string context, Exception? ex)
    {
        try
        {
            lock (FileLock)
            {
                Directory.CreateDirectory(DataDir);
                string entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}\n{ex}\n\n";
                File.AppendAllText(CrashLogPath, entry);
            }
        }
        catch { /* ignore logging errors */ }
    }
}

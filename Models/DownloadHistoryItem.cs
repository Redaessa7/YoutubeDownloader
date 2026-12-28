using System;

namespace OcTubeDownloader.Models;

public class DownloadHistoryItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string FormatSummary { get; set; } = string.Empty;
    public bool IsPlaylist { get; set; }
    public string Status { get; set; } = "Completed";
    public DateTime Timestamp { get; set; } = DateTime.Now;
}

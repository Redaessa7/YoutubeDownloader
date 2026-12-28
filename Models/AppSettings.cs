namespace OcTubeDownloader.Models;

public class AppSettings
{
    public string DefaultDownloadFolder { get; set; } = string.Empty;
    public string DefaultContainer { get; set; } = "mp4";
    public string DefaultAudioFormat { get; set; } = "mp3";
    public int ConcurrentFragments { get; set; } = 8;
    public int MaxConcurrentDownloads { get; set; } = 2;
    public string SpeedLimit { get; set; } = string.Empty;
    public bool AutoDetectClipboard { get; set; } = false;
    public bool MinimizeToTray { get; set; } = true;
    public bool ShowNotifications { get; set; } = true;
}

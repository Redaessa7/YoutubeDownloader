namespace OcTubeDownloader.Sources;

public interface IMediaSource
{
    string Name { get; }
    string BadgeColor { get; }
    string BadgeBackground { get; }
    bool SupportsPlaylists { get; }
    bool PreferOriginalAudioNote { get; }
    bool RequiresJsRuntime { get; }

    bool CanHandle(string url);
    bool IsPlaylistUrl(string url);
    string GetExtraAnalyzeArgs(string url) => string.Empty;
    string GetExtraDownloadArgs(string url) => string.Empty;
}

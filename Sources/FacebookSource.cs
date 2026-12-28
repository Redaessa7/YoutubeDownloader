using System;

namespace OcTubeDownloader.Sources;

public sealed class FacebookSource : IMediaSource
{
    public string Name => "Facebook";
    public string BadgeColor => "#60A5FA";
    public string BadgeBackground => "#331877F2";
    public bool SupportsPlaylists => false;
    public bool PreferOriginalAudioNote => false;
    public bool RequiresJsRuntime => false;

    public bool CanHandle(string url)
        => url.Contains("facebook.com/", StringComparison.OrdinalIgnoreCase)
        || url.Contains("fb.watch/", StringComparison.OrdinalIgnoreCase)
        || url.Contains("fb.com/", StringComparison.OrdinalIgnoreCase);

    public bool IsPlaylistUrl(string url) => false;
}

using System;
using System.Text.RegularExpressions;

namespace OcTubeDownloader.Sources;

public sealed class YouTubeSource : IMediaSource
{
    public string Name => "YouTube";
    public string BadgeColor => "#FF6060";
    public string BadgeBackground => "#33FF2020";
    public bool SupportsPlaylists => true;
    public bool PreferOriginalAudioNote => true;
    public bool RequiresJsRuntime => true;

    public bool CanHandle(string url)
        => url.Contains("youtube.com/", StringComparison.OrdinalIgnoreCase)
        || url.Contains("youtu.be/", StringComparison.OrdinalIgnoreCase)
        || url.Contains("music.youtube.com/", StringComparison.OrdinalIgnoreCase);

    public bool IsPlaylistUrl(string url)
    {
        bool hasList = url.Contains("list=", StringComparison.OrdinalIgnoreCase);
        bool hasVideo = Regex.IsMatch(url, @"[?&]v=[\w-]+", RegexOptions.IgnoreCase);
        return hasList && !hasVideo;
    }
}

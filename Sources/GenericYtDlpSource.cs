using System;

namespace OcTubeDownloader.Sources;

public sealed class GenericYtDlpSource : IMediaSource
{
    public string Name => "Web Video";
    public string BadgeColor => "#A78BFA";
    public string BadgeBackground => "#338B5CF6";
    public bool SupportsPlaylists => true;
    public bool PreferOriginalAudioNote => false;
    public bool RequiresJsRuntime => false;

    public bool CanHandle(string url)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    public bool IsPlaylistUrl(string url) => false;
}

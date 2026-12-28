using System;
using System.Collections.Generic;
using System.Linq;

namespace OcTubeDownloader.Sources;

public static class MediaSourceRegistry
{
    private static readonly List<IMediaSource> Providers =
    [
        new YouTubeSource(),
        new FacebookSource(),
        // Add new sources (e.g., TikTokSource, InstagramSource) above GenericYtDlpSource
        new GenericYtDlpSource()
    ];

    public static IMediaSource Resolve(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return Providers[^1];

        return Providers.FirstOrDefault(p => p.CanHandle(url)) ?? Providers[^1];
    }

    public static bool IsSupportedUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}

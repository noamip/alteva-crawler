using System.Text.RegularExpressions;

namespace Crawler.Domain.Links;

/// <summary>
/// Turns raw hrefs into canonical absolute http(s) URLs so the same page is recognized
/// no matter how it was linked.
/// </summary>
public static partial class UrlNormalizer
{
    /// <summary>
    /// Parses a URL typed by a user, e.g. "https://example.com/a#top" or just "example.com/a".
    /// Input without a scheme is treated as https; any scheme other than http(s) is rejected.
    /// </summary>
    public static bool TryNormalizeAbsolute(string? input, out Uri normalized)
    {
        normalized = null!;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var candidate = input.Trim();
        if (!ExplicitScheme().IsMatch(candidate))
        {
            candidate = "https://" + candidate.TrimStart('/');
        }

        return Uri.TryCreate(candidate, UriKind.Absolute, out var uri) && TryNormalize(uri, out normalized);
    }

    /// <summary>
    /// "scheme:" at the start, e.g. "https://", "mailto:", "javascript:". A colon followed by digits is a port
    /// ("localhost:8080"), not a scheme.
    /// </summary>
    [GeneratedRegex(@"^[a-zA-Z][a-zA-Z0-9+.\-]*:(?!\d)")]
    private static partial Regex ExplicitScheme();

    /// <summary>
    /// Resolves an href found on a page against the page's base URL.
    /// Returns false for empty hrefs, fragment-only links to the same page are still resolved,
    /// and non-http(s) schemes (mailto:, tel:, javascript:, ...) are rejected.
    /// </summary>
    public static bool TryResolve(Uri baseUri, string? href, out Uri normalized)
    {
        normalized = null!;
        if (string.IsNullOrWhiteSpace(href)
            || !Uri.TryCreate(baseUri, href.Trim(), out var resolved))
        {
            return false;
        }

        return TryNormalize(resolved, out normalized);
    }

    /// <summary>
    /// Canonical form: http(s) only, lower-case scheme and host (done by <see cref="Uri"/>),
    /// default port removed, fragment removed, empty path becomes "/". Query string is kept
    /// because it can identify a different resource.
    /// </summary>
    public static bool TryNormalize(Uri uri, out Uri normalized)
    {
        normalized = null!;
        if (!uri.IsAbsoluteUri
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(uri.Host))
        {
            return false;
        }

        var builder = new UriBuilder(uri)
        {
            Fragment = string.Empty,
            Port = uri.IsDefaultPort ? -1 : uri.Port,
            UserName = string.Empty,
            Password = string.Empty,
        };
        if (string.IsNullOrEmpty(builder.Path))
        {
            builder.Path = "/";
        }

        normalized = builder.Uri;
        return true;
    }

    /// <summary>
    /// True when <paramref name="uri"/> belongs to the job's starting domain. Hosts are compared
    /// case-insensitively and a leading "www." is ignored, so example.com and www.example.com match.
    /// </summary>
    public static bool IsSameSite(Uri uri, string startingHost) =>
        string.Equals(StripWww(uri.Host), StripWww(startingHost), StringComparison.OrdinalIgnoreCase);

    private static string StripWww(string host) =>
        host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;
}

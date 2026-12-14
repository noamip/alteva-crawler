namespace Crawler.Domain.Links;

/// <summary>
/// Turns raw hrefs into canonical absolute http(s) URLs so the same page is recognized
/// no matter how it was linked.
/// </summary>
public static class UrlNormalizer
{
    /// <summary>Parses user input such as "https://example.com/a#top" into a normalized absolute URL.</summary>
    public static bool TryNormalizeAbsolute(string? input, out Uri normalized)
    {
        normalized = null!;
        if (string.IsNullOrWhiteSpace(input)
            || !Uri.TryCreate(input.Trim(), UriKind.Absolute, out var uri))
        {
            return false;
        }

        return TryNormalize(uri, out normalized);
    }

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

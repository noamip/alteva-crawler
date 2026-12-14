namespace Crawler.Domain.Links;

public sealed record AnalyzedLink(Uri Url, bool IsInternal);

public sealed record PageLinkAnalysis(IReadOnlyList<AnalyzedLink> Links, int InternalCount, double DomainLinkRatio)
{
    public int TotalCount => Links.Count;
}

public static class PageLinkAnalyzer
{
    /// <summary>
    /// Resolves and de-duplicates the hrefs of one page and classifies each as internal or external.
    /// Unusable hrefs (non-http(s) schemes, malformed values) are dropped and do not count toward the ratio.
    /// </summary>
    public static PageLinkAnalysis Analyze(Uri baseUri, IEnumerable<string?> hrefs, string startingHost)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var links = new List<AnalyzedLink>();

        foreach (var href in hrefs)
        {
            if (UrlNormalizer.TryResolve(baseUri, href, out var url) && seen.Add(url.AbsoluteUri))
            {
                links.Add(new AnalyzedLink(url, UrlNormalizer.IsSameSite(url, startingHost)));
            }
        }

        var internalCount = links.Count(l => l.IsInternal);
        return new PageLinkAnalysis(links, internalCount, DomainLinkRatio.Calculate(internalCount, links.Count));
    }
}

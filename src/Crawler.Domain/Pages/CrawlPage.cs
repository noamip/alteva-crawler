using Crawler.Domain.Links;

namespace Crawler.Domain.Pages;

/// <summary>A page discovered by a job. ParentPageId is the tree edge (parent → child).</summary>
public sealed class CrawlPage
{
    private CrawlPage()
    {
    }

    public Guid Id { get; private set; }
    public Guid JobId { get; private set; }
    public Guid? ParentPageId { get; private set; }
    public string Url { get; private set; } = null!;
    public byte[] UrlHash { get; private set; } = null!;

    /// <summary>Where the page was finally served from, when that differs from <see cref="Url"/> (redirects).</summary>
    public string? FinalUrl { get; private set; }

    /// <summary>Hash of the URL the content was actually read from (final URL or <see cref="Url"/>); set once crawled.</summary>
    public byte[]? FinalUrlHash { get; private set; }
    public int Depth { get; private set; }
    public CrawlPageStatus Status { get; private set; }
    public int? HttpStatusCode { get; private set; }
    public int LinkCount { get; private set; }
    public int InternalLinkCount { get; private set; }
    public double DomainLinkRatio { get; private set; }
    public string? Error { get; private set; }
    public DateTimeOffset DiscoveredAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }

    public bool IsRoot => ParentPageId is null;

    public static CrawlPage Discover(Guid jobId, Guid? parentPageId, Uri normalizedUrl, int depth, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        JobId = jobId,
        ParentPageId = parentPageId,
        Url = normalizedUrl.AbsoluteUri,
        UrlHash = Links.UrlHash.Of(normalizedUrl),
        Depth = depth,
        Status = CrawlPageStatus.Queued,
        DiscoveredAt = now,
    };

    public void MarkCrawled(Uri finalUrl, int httpStatusCode, PageLinkAnalysis analysis, DateTimeOffset now)
    {
        FinalUrl = finalUrl.AbsoluteUri == Url ? null : finalUrl.AbsoluteUri;
        FinalUrlHash = Links.UrlHash.Of(finalUrl);
        HttpStatusCode = httpStatusCode;
        LinkCount = analysis.TotalCount;
        InternalLinkCount = analysis.InternalCount;
        DomainLinkRatio = analysis.DomainLinkRatio;
        Finish(CrawlPageStatus.Crawled, now, error: null);
    }

    public void MarkSkipped(int? httpStatusCode, string reason, DateTimeOffset now)
    {
        HttpStatusCode = httpStatusCode;
        Finish(CrawlPageStatus.Skipped, now, reason);
    }

    public void MarkFailed(int? httpStatusCode, string reason, DateTimeOffset now)
    {
        HttpStatusCode = httpStatusCode;
        Finish(CrawlPageStatus.Failed, now, reason);
    }

    private void Finish(CrawlPageStatus status, DateTimeOffset now, string? error)
    {
        if (Status != CrawlPageStatus.Queued)
        {
            throw new InvalidOperationException($"Page {Id} was already processed ({Status}).");
        }

        Status = status;
        Error = Reason.Truncate(error);
        ProcessedAt = now;
    }
}

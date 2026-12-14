namespace Crawler.Domain.Pages;

public enum CrawlPageStatus
{
    /// <summary>Discovered and waiting for a worker.</summary>
    Queued,

    /// <summary>Fetched as HTML and its links were stored.</summary>
    Crawled,

    /// <summary>Fetched but not crawled, e.g. not HTML or the job was canceled.</summary>
    Skipped,

    /// <summary>Could not be fetched after retries.</summary>
    Failed,
}

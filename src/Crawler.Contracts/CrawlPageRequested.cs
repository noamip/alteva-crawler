namespace Crawler.Contracts;

/// <summary>
/// Asks a worker to crawl one page. The page row already exists (status Queued) when this is published,
/// so the message only identifies it; Url and Depth are included for logging and debugging.
/// </summary>
public sealed record CrawlPageRequested(Guid JobId, Guid PageId, string Url, int Depth);

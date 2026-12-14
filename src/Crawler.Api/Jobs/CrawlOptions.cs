namespace Crawler.Api.Jobs;

public sealed class CrawlOptions
{
    public const string SectionName = "Crawl";

    public int DefaultMaxDepth { get; init; } = 2;
    public int MaxAllowedDepth { get; init; } = 5;
    public int MaxPagesPerJob { get; init; } = 200;
}

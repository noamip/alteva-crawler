namespace Crawler.Domain.Jobs;

public enum CrawlJobStatus
{
    Pending,
    Running,
    Completed,
    Failed,
    Canceled,
}

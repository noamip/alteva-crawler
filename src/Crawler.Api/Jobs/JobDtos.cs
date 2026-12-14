using Crawler.Domain.Jobs;
using Crawler.Domain.Pages;

namespace Crawler.Api.Jobs;

public sealed record CreateJobRequest(string? Url, int? MaxDepth);

public sealed record CreateJobResponse(Guid JobId);

public sealed record PageCounts(int Total, int Queued, int Crawled, int Skipped, int Failed);

public sealed record JobDto(
    Guid JobId,
    string Url,
    CrawlJobStatus Status,
    int MaxDepth,
    int MaxPages,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    string? FailureReason,
    bool PageLimitReached,
    PageCounts Pages);

public sealed record JobSummaryDto(
    Guid JobId,
    string Url,
    CrawlJobStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    int PageCount);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public sealed record PageNodeDto(
    Guid PageId,
    string Url,
    string? FinalUrl,
    int Depth,
    CrawlPageStatus Status,
    int? HttpStatusCode,
    int LinkCount,
    int InternalLinkCount,
    double DomainLinkRatio,
    string? Error,
    IReadOnlyList<PageNodeDto> Children);

public sealed record PageLinkDto(string Url, bool IsInternal);

using Crawler.Domain.Pages;
using Crawler.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Crawler.Api.Jobs;

public sealed class JobQueries(CrawlerDbContext db)
{
    public async Task<JobDto?> GetJobAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await db.Jobs.AsNoTracking().SingleOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job is null)
        {
            return null;
        }

        var counts = await db.Pages.AsNoTracking()
            .Where(p => p.JobId == jobId)
            .GroupBy(p => p.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, cancellationToken);

        int Count(CrawlPageStatus status) => counts.GetValueOrDefault(status);

        return new JobDto(
            job.Id, job.Url, job.Status, job.MaxDepth, job.MaxPages,
            job.CreatedAt, job.StartedAt, job.CompletedAt, job.FailureReason, job.PageLimitReached,
            new PageCounts(
                counts.Values.Sum(),
                Count(CrawlPageStatus.Queued),
                Count(CrawlPageStatus.Crawled),
                Count(CrawlPageStatus.Skipped),
                Count(CrawlPageStatus.Failed)));
    }

    /// <summary>Builds the discovery tree (parent → child) in memory; a job has at most MaxPages pages.</summary>
    public async Task<PageNodeDto?> GetTreeAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var pages = await db.Pages.AsNoTracking()
            .Where(p => p.JobId == jobId)
            .OrderBy(p => p.Depth).ThenBy(p => p.Url)
            .ToListAsync(cancellationToken);

        var root = pages.FirstOrDefault(p => p.IsRoot);
        if (root is null)
        {
            return null;
        }

        var childrenByParent = pages.Where(p => !p.IsRoot).ToLookup(p => p.ParentPageId!.Value);

        PageNodeDto ToNode(CrawlPage page) => new(
            page.Id, page.Url, page.FinalUrl, page.Depth, page.Status, page.HttpStatusCode,
            page.LinkCount, page.InternalLinkCount, page.DomainLinkRatio, page.Error,
            childrenByParent[page.Id].Select(ToNode).ToList());

        return ToNode(root);
    }

    public async Task<IReadOnlyList<PageLinkDto>?> GetPageLinksAsync(Guid jobId, Guid pageId, CancellationToken cancellationToken)
    {
        var pageExists = await db.Pages.AnyAsync(p => p.Id == pageId && p.JobId == jobId, cancellationToken);
        if (!pageExists)
        {
            return null;
        }

        return await db.PageLinks.AsNoTracking()
            .Where(l => l.PageId == pageId)
            .OrderBy(l => !l.IsInternal).ThenBy(l => l.Url)
            .Select(l => new PageLinkDto(l.Url, l.IsInternal))
            .ToListAsync(cancellationToken);
    }

    public async Task<PagedResult<JobSummaryDto>> GetHistoryAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        var totalCount = await db.Jobs.CountAsync(cancellationToken);
        var items = await db.Jobs.AsNoTracking()
            .OrderByDescending(j => j.CreatedAt).ThenByDescending(j => j.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(j => new JobSummaryDto(
                j.Id, j.Url, j.Status, j.CreatedAt, j.StartedAt, j.CompletedAt,
                db.Pages.Count(p => p.JobId == j.Id)))
            .ToListAsync(cancellationToken);

        return new PagedResult<JobSummaryDto>(items, page, pageSize, totalCount);
    }
}

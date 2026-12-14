using Crawler.Contracts;
using Crawler.Domain.Jobs;
using Crawler.Domain.Links;
using Crawler.Domain.Pages;
using Crawler.Infrastructure.Crawling;
using Crawler.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Crawler.Worker.Crawling;

/// <summary>
/// Crawls one page and records the result. Must run inside a database transaction owned by the caller
/// (the MassTransit consumer outbox), so the row lock, the writes and the outgoing messages commit together.
/// </summary>
public sealed class CrawlPageHandler(
    CrawlerDbContext db,
    IPageFetcher fetcher,
    TimeProvider clock,
    ILogger<CrawlPageHandler> logger)
{
    public async Task HandleAsync(CrawlPageRequested message, IPageQueue queue, CancellationToken cancellationToken)
    {
        // Cheap duplicate check before doing network work; repeated after taking the lock.
        var queued = await db.Pages.AsNoTracking()
            .Where(p => p.Id == message.PageId && p.JobId == message.JobId)
            .Select(p => new { p.Url, p.Status })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new UnknownPageException(message.JobId, message.PageId);

        if (queued.Status != CrawlPageStatus.Queued)
        {
            logger.LogInformation("Page already processed ({Status}), ignoring duplicate delivery", queued.Status);
            return;
        }

        var fetchResult = await fetcher.FetchAsync(new Uri(queued.Url), cancellationToken);

        // Serialize with other workers processing pages of the same job.
        var job = await db.LockJobAsync(message.JobId, cancellationToken)
            ?? throw new UnknownPageException(message.JobId, message.PageId);
        var page = await db.Pages.SingleAsync(p => p.Id == message.PageId, cancellationToken);

        if (page.Status != CrawlPageStatus.Queued)
        {
            logger.LogInformation("Page was processed concurrently ({Status}), ignoring duplicate delivery", page.Status);
            return;
        }

        var now = clock.GetUtcNow();
        if (job.IsTerminal)
        {
            page.MarkSkipped(null, $"Job is {job.Status}", now);
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        job.MarkRunning(now);
        var analysis = RecordResult(job, page, fetchResult, now);
        if (analysis is not null && page.Depth < job.MaxDepth)
        {
            await QueueChildPagesAsync(job, page, analysis, queue, now, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await CompleteJobIfDoneAsync(job, now, cancellationToken);
    }

    /// <summary>Stores the fetch outcome on the page. Returns the link analysis when the page was crawled.</summary>
    private PageLinkAnalysis? RecordResult(CrawlJob job, CrawlPage page, FetchResult result, DateTimeOffset now)
    {
        switch (result)
        {
            case HtmlPage html when !job.IsSameSite(html.FinalUrl):
                page.MarkSkipped(html.StatusCode, $"Redirected outside the starting domain to {html.FinalUrl}", now);
                return null;

            case HtmlPage html:
                var extracted = HtmlLinkExtractor.Extract(html.Html, html.FinalUrl);
                var analysis = PageLinkAnalyzer.Analyze(extracted.BaseUri, extracted.Hrefs, job.StartingHost);
                page.MarkCrawled(html.StatusCode, analysis, now);
                db.PageLinks.AddRange(analysis.Links.Select(link => PageLink.From(page.Id, link)));
                logger.LogInformation(
                    "Crawled page: {LinkCount} links, {InternalLinkCount} internal, ratio {DomainLinkRatio:F3}",
                    analysis.TotalCount, analysis.InternalCount, analysis.DomainLinkRatio);
                return analysis;

            case NonHtmlContent nonHtml:
                page.MarkSkipped(nonHtml.StatusCode, $"Not HTML ({nonHtml.ContentType})", now);
                return null;

            case FetchFailed failed:
                page.MarkFailed(failed.StatusCode, failed.Reason, now);
                logger.LogWarning("Page failed: {Reason}", failed.Reason);
                if (page.IsRoot)
                {
                    job.Fail($"Start page could not be fetched: {failed.Reason}", now);
                }

                return null;

            default:
                throw new InvalidOperationException($"Unexpected fetch result {result.GetType().Name}.");
        }
    }

    /// <summary>
    /// Adds internal links that this job has not seen yet as Queued pages, up to the job's page limit,
    /// and publishes one message per new page.
    /// </summary>
    private async Task QueueChildPagesAsync(
        CrawlJob job, CrawlPage parent, PageLinkAnalysis analysis, IPageQueue queue, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var candidates = analysis.Links
            .Where(l => l.IsInternal)
            .Select(l => job.ToCrawlUrl(l.Url))
            .DistinctBy(url => url.AbsoluteUri)
            .Select(url => (Url: url, Hash: UrlHash.Of(url)))
            .ToList();
        if (candidates.Count == 0)
        {
            return;
        }

        var hashes = candidates.Select(c => c.Hash).ToList();
        var known = await db.Pages
            .Where(p => p.JobId == job.Id && hashes.Contains(p.UrlHash))
            .Select(p => p.UrlHash)
            .ToListAsync(cancellationToken);
        var knownSet = known.Select(Convert.ToHexString).ToHashSet();

        var remaining = job.MaxPages - await db.Pages.CountAsync(p => p.JobId == job.Id, cancellationToken);
        var newPages = candidates
            .Where(c => !knownSet.Contains(Convert.ToHexString(c.Hash)))
            .Take(Math.Max(remaining, 0))
            .Select(c => CrawlPage.Discover(job.Id, parent.Id, c.Url, parent.Depth + 1, now))
            .ToList();

        db.Pages.AddRange(newPages);
        foreach (var child in newPages)
        {
            await queue.EnqueueAsync(new CrawlPageRequested(job.Id, child.Id, child.Url, child.Depth), cancellationToken);
        }

        if (newPages.Count < candidates.Count - knownSet.Count)
        {
            job.MarkPageLimitReached();
            logger.LogWarning("Page limit of {MaxPages} reached, some links were not queued", job.MaxPages);
        }
    }

    private async Task CompleteJobIfDoneAsync(CrawlJob job, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (job.IsTerminal
            || await db.Pages.AnyAsync(p => p.JobId == job.Id && p.Status == CrawlPageStatus.Queued, cancellationToken))
        {
            return;
        }

        job.Complete(now);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Job completed");
    }
}

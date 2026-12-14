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

        var startingHost = await db.Jobs.Where(j => j.Id == message.JobId).Select(j => j.StartingHost).SingleAsync(cancellationToken);
        var fetchResult = await fetcher.FetchAsync(new Uri(queued.Url), startingHost, cancellationToken);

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
        var analysis = await RecordResultAsync(job, page, fetchResult, now, cancellationToken);
        if (analysis is not null && page.Depth < job.MaxDepth)
        {
            await QueueChildPagesAsync(job, page, analysis, queue, now, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await CompleteJobIfDoneAsync(job, now, cancellationToken);
    }

    /// <summary>Stores the fetch outcome on the page. Returns the link analysis when the page was crawled.</summary>
    private async Task<PageLinkAnalysis?> RecordResultAsync(
        CrawlJob job, CrawlPage page, FetchResult result, DateTimeOffset now, CancellationToken cancellationToken)
    {
        switch (result)
        {
            case HtmlPage html:
                // The fetcher only follows same-site redirects; map www variants onto the starting host for de-dup.
                var finalUrl = job.ToCrawlUrl(html.FinalUrl);
                var duplicateOf = await FindCrawledPageWithFinalUrlAsync(page, finalUrl, cancellationToken);
                if (duplicateOf is not null)
                {
                    page.MarkSkipped(html.StatusCode, $"Duplicate: {finalUrl} was already crawled via {duplicateOf}", now);
                    return null;
                }

                // Relative links resolve against the final URL (after redirects), e.g. /a → /a/ changes "b" to /a/b.
                var extracted = HtmlLinkExtractor.Extract(html.Html, finalUrl);
                var analysis = PageLinkAnalyzer.Analyze(extracted.BaseUri, extracted.Hrefs, job.StartingHost);
                page.MarkCrawled(finalUrl, html.StatusCode, analysis, now);
                db.PageLinks.AddRange(analysis.Links.Select(link => PageLink.From(page.Id, link)));
                logger.LogInformation(
                    "Crawled page: {LinkCount} links, {InternalLinkCount} internal, ratio {DomainLinkRatio:F3}",
                    analysis.TotalCount, analysis.InternalCount, analysis.DomainLinkRatio);
                return analysis;

            case RedirectRefused refused:
                page.MarkSkipped(refused.StatusCode, refused.Reason, now);
                logger.LogInformation("Redirect not followed: {Reason}", refused.Reason);
                return null;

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

    /// <summary>Another page of the job that was already crawled from the same final URL (e.g. /a and /a/ via redirect).</summary>
    private Task<string?> FindCrawledPageWithFinalUrlAsync(CrawlPage page, Uri finalUrl, CancellationToken cancellationToken)
    {
        var finalHash = UrlHash.Of(finalUrl);
        return db.Pages
            .Where(p => p.JobId == page.JobId && p.Id != page.Id && p.Status == CrawlPageStatus.Crawled && p.FinalUrlHash == finalHash)
            .Select(p => p.Url)
            .FirstOrDefaultAsync(cancellationToken);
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
        // A link is known if a page has it as its URL, or was redirected to it.
        var known = await db.Pages
            .Where(p => p.JobId == job.Id && (hashes.Contains(p.UrlHash) || hashes.Contains(p.FinalUrlHash!)))
            .Select(p => new { p.UrlHash, p.FinalUrlHash })
            .ToListAsync(cancellationToken);
        var knownSet = known
            .SelectMany(k => k.FinalUrlHash is null ? [k.UrlHash] : new[] { k.UrlHash, k.FinalUrlHash })
            .Select(Convert.ToHexString)
            .ToHashSet();
        var knownCandidates = candidates.Count(c => knownSet.Contains(Convert.ToHexString(c.Hash)));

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

        if (newPages.Count < candidates.Count - knownCandidates)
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

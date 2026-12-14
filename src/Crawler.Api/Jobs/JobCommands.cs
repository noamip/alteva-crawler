using Crawler.Contracts;
using Crawler.Domain.Jobs;
using Crawler.Domain.Pages;
using Crawler.Infrastructure.Persistence;
using MassTransit;
using Microsoft.Extensions.Options;

namespace Crawler.Api.Jobs;

public enum CancelJobResult
{
    Canceled,
    NotFound,
    AlreadyFinished,
}

public sealed class JobCommands(
    CrawlerDbContext db,
    IPublishEndpoint publishEndpoint,
    IOptions<CrawlOptions> options,
    TimeProvider clock,
    ILogger<JobCommands> logger)
{
    /// <summary>
    /// Saves the job, its root page and the first crawl message in one transaction (bus outbox),
    /// so a job can never exist without its message or the other way round.
    /// </summary>
    public async Task<Guid> CreateAsync(Uri normalizedUrl, int? maxDepth, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var job = CrawlJob.Create(normalizedUrl, maxDepth ?? options.Value.DefaultMaxDepth, options.Value.MaxPagesPerJob, now);
        var root = CrawlPage.Discover(job.Id, parentPageId: null, normalizedUrl, depth: 0, now);

        db.Jobs.Add(job);
        db.Pages.Add(root);
        await publishEndpoint.Publish(new CrawlPageRequested(job.Id, root.Id, root.Url, root.Depth), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        using (logger.BeginScope(new Dictionary<string, object> { ["JobId"] = job.Id }))
        {
            logger.LogInformation("Created crawl job for {Url} with max depth {MaxDepth}", job.Url, job.MaxDepth);
        }

        return job.Id;
    }

    /// <summary>Locks the job row so cancel cannot overwrite a completion written by a worker at the same time.</summary>
    public async Task<CancelJobResult> CancelAsync(Guid jobId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var job = await db.LockJobAsync(jobId, cancellationToken);
        if (job is null)
        {
            return CancelJobResult.NotFound;
        }

        if (!job.TryCancel(clock.GetUtcNow()))
        {
            return CancelJobResult.AlreadyFinished;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        using (logger.BeginScope(new Dictionary<string, object> { ["JobId"] = jobId }))
        {
            logger.LogInformation("Canceled crawl job");
        }

        return CancelJobResult.Canceled;
    }
}

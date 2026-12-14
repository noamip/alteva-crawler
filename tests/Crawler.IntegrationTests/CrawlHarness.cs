using System.Collections.Concurrent;
using System.Data;
using Crawler.Contracts;
using Crawler.Domain.Jobs;
using Crawler.Domain.Links;
using Crawler.Domain.Pages;
using Crawler.Infrastructure.Crawling;
using Crawler.Worker.Crawling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Crawler.IntegrationTests;

/// <summary>
/// Runs the real CrawlPageHandler against Postgres and the fixture site. Each message is handled in its own
/// DbContext and transaction, like the MassTransit consumer outbox does; published messages go to an in-memory queue.
/// </summary>
public sealed class CrawlHarness(PostgresFixture postgres) : IPageQueue
{
    private readonly ConcurrentQueue<CrawlPageRequested> _queue = new();

    public FixtureSiteHandler Site { get; } = new();

    public Task EnqueueAsync(CrawlPageRequested message, CancellationToken cancellationToken)
    {
        _queue.Enqueue(message);
        return Task.CompletedTask;
    }

    /// <summary>Creates a job the same way the API does and returns the message for its root page.</summary>
    public async Task<CrawlPageRequested> CreateJobAsync(string url, int maxDepth = 2, int maxPages = 200)
    {
        Assert.True(UrlNormalizer.TryNormalizeAbsolute(url, out var normalized));
        var now = DateTimeOffset.UtcNow;
        var job = CrawlJob.Create(normalized, maxDepth, maxPages, now);
        var root = CrawlPage.Discover(job.Id, null, normalized, 0, now);

        await using var db = postgres.CreateDbContext();
        db.AddRange(job, root);
        await db.SaveChangesAsync();
        return new CrawlPageRequested(job.Id, root.Id, root.Url, 0);
    }

    /// <summary>Delivers the message and everything it publishes until the queue is empty.</summary>
    public async Task RunToCompletionAsync(CrawlPageRequested first)
    {
        _queue.Enqueue(first);
        while (_queue.TryDequeue(out var message))
        {
            await DeliverAsync(message);
        }
    }

    public async Task DeliverAsync(CrawlPageRequested message)
    {
        await using var db = postgres.CreateDbContext();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var handler = new CrawlPageHandler(
            db,
            new HttpPageFetcher(new HttpClient(Site)),
            new JobCompletion(db, NullLogger<JobCompletion>.Instance),
            TimeProvider.System,
            NullLogger<CrawlPageHandler>.Instance);
        await handler.HandleAsync(message, this, CancellationToken.None);
        await transaction.CommitAsync();
    }

    public int PendingMessages => _queue.Count;

    public async Task<CrawlJob> GetJobAsync(Guid jobId)
    {
        await using var db = postgres.CreateDbContext();
        return await db.Jobs.AsNoTracking().SingleAsync(j => j.Id == jobId);
    }

    public async Task<List<CrawlPage>> GetPagesAsync(Guid jobId)
    {
        await using var db = postgres.CreateDbContext();
        return await db.Pages.AsNoTracking().Where(p => p.JobId == jobId).ToListAsync();
    }

    public async Task<int> CountLinksAsync(Guid jobId)
    {
        await using var db = postgres.CreateDbContext();
        return await db.PageLinks.CountAsync(l => db.Pages.Any(p => p.Id == l.PageId && p.JobId == jobId));
    }
}

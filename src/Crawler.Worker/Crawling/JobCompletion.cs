using Crawler.Domain.Jobs;
using Crawler.Domain.Pages;
using Crawler.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Crawler.Worker.Crawling;

/// <summary>
/// Completes a job once none of its pages is Queued. Callers must hold the job-row lock
/// (<see cref="CrawlerDbContext.LockJobAsync"/>) so two workers cannot both miss the last page.
/// </summary>
public sealed class JobCompletion(CrawlerDbContext db, ILogger<JobCompletion> logger)
{
    public async Task CompleteIfDoneAsync(CrawlJob job, DateTimeOffset now, CancellationToken cancellationToken)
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

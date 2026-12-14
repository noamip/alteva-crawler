using Crawler.Contracts;
using Crawler.Domain.Pages;
using Crawler.Infrastructure.Persistence;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Crawler.Worker.Crawling;

/// <summary>
/// Handles crawl messages that ended in the dead-letter queue. Without this, the page would stay Queued and the job
/// Running forever. Marks the page Failed (only if still Queued, so redelivered faults are harmless), fails the job if
/// it was the start page (same rule as the crawl handler), and otherwise completes the job when nothing is left to crawl.
/// </summary>
public sealed class CrawlPageFaultConsumer(
    CrawlerDbContext db,
    JobCompletion completion,
    TimeProvider clock,
    ILogger<CrawlPageFaultConsumer> logger) : IConsumer<Fault<CrawlPageRequested>>
{
    public async Task Consume(ConsumeContext<Fault<CrawlPageRequested>> context)
    {
        var message = context.Message.Message;
        var cancellationToken = context.CancellationToken;
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["JobId"] = message.JobId,
            ["PageId"] = message.PageId,
            ["Url"] = message.Url,
        });

        var firstError = context.Message.Exceptions.FirstOrDefault()?.Message ?? "unknown error";
        var reason = $"Dead-lettered: {firstError}";

        // Same job-row lock as CrawlPageHandler, so this cannot race with a worker finishing another page.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var job = await db.LockJobAsync(message.JobId, cancellationToken);
        var page = job is null
            ? null
            : await db.Pages.SingleOrDefaultAsync(p => p.Id == message.PageId && p.JobId == message.JobId, cancellationToken);

        if (job is null || page is null)
        {
            logger.LogWarning("Dead-lettered message refers to an unknown job or page; nothing to update ({Reason})", reason);
            return;
        }

        if (page.Status != CrawlPageStatus.Queued)
        {
            logger.LogInformation("Page is already {Status}; ignoring fault", page.Status);
            return;
        }

        var now = clock.GetUtcNow();
        page.MarkFailed(httpStatusCode: null, reason, now);
        job.FailIfStartPageNotCrawled(page, now, deadLettered: true);

        await db.SaveChangesAsync(cancellationToken);
        await completion.CompleteIfDoneAsync(job, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogWarning("Marked dead-lettered page as failed: {Reason}", reason);
    }
}

public sealed class CrawlPageFaultConsumerDefinition : ConsumerDefinition<CrawlPageFaultConsumer>
{
    public CrawlPageFaultConsumerDefinition()
    {
        EndpointName = "crawl-page-fault";
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<CrawlPageFaultConsumer> consumerConfigurator,
        IRegistrationContext context) =>
        endpointConfigurator.UseMessageRetry(TransientRetryPolicy.Configure);
}

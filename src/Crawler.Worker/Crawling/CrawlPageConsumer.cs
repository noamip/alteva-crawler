using Crawler.Contracts;
using Crawler.Infrastructure.Persistence;
using MassTransit;

namespace Crawler.Worker.Crawling;

public sealed class CrawlPageConsumer(CrawlPageHandler handler, ILogger<CrawlPageConsumer> logger) : IConsumer<CrawlPageRequested>
{
    public async Task Consume(ConsumeContext<CrawlPageRequested> context)
    {
        var message = context.Message;
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["JobId"] = message.JobId,
            ["PageId"] = message.PageId,
            ["Url"] = message.Url,
            ["Depth"] = message.Depth,
        });

        await handler.HandleAsync(message, new OutboxPageQueue(context), context.CancellationToken);
    }

    private sealed class OutboxPageQueue(ConsumeContext context) : IPageQueue
    {
        public Task EnqueueAsync(CrawlPageRequested message, CancellationToken cancellationToken) =>
            context.Publish(message, cancellationToken);
    }
}

public sealed class CrawlPageConsumerDefinition : ConsumerDefinition<CrawlPageConsumer>
{
    public CrawlPageConsumerDefinition()
    {
        EndpointName = "crawl-page";
        ConcurrentMessageLimit = 8;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<CrawlPageConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        // Retry only transient infrastructure failures. Anything else (or retries exhausted) is moved by
        // MassTransit to the "crawl-page_error" dead-letter queue, and a Fault<CrawlPageRequested> is published
        // (handled by CrawlPageFaultConsumer).
        endpointConfigurator.UseMessageRetry(TransientRetryPolicy.Configure);

        // Inbox (de-duplicates by MessageId) + outbox (published messages commit with the database changes).
        endpointConfigurator.UseEntityFrameworkOutbox<CrawlerDbContext>(context);
    }
}

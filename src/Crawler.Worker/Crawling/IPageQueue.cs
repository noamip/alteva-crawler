using Crawler.Contracts;

namespace Crawler.Worker.Crawling;

/// <summary>Where newly discovered pages are sent. In production this is the MassTransit outbox.</summary>
public interface IPageQueue
{
    Task EnqueueAsync(CrawlPageRequested message, CancellationToken cancellationToken);
}

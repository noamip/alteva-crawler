using MassTransit;

namespace Crawler.Worker.Crawling;

public static class CrawlConsumerRegistration
{
    /// <summary>Consumers of the worker. Shared by Program and the integration tests so both use the same setup.</summary>
    public static void AddCrawlConsumers(this IBusRegistrationConfigurator bus)
    {
        bus.AddConsumer<CrawlPageConsumer, CrawlPageConsumerDefinition>();
        bus.AddConsumer<CrawlPageFaultConsumer, CrawlPageFaultConsumerDefinition>();
    }

    /// <summary>Application services the consumers depend on.</summary>
    public static IServiceCollection AddCrawlServices(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<CrawlPageHandler>();
        services.AddScoped<JobCompletion>();
        return services;
    }
}

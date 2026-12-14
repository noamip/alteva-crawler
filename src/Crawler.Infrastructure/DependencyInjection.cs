using System.Data;
using Crawler.Contracts;
using Crawler.Infrastructure.Messaging;
using Crawler.Infrastructure.Persistence;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Crawler.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddCrawlerPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Crawler")
            ?? throw new InvalidOperationException("Connection string 'Crawler' is not configured.");

        services.AddDbContext<CrawlerDbContext>(o => ConfigureDbContext(o, connectionString));
        services.AddHealthChecks().AddNpgSql(connectionString, name: "postgres", tags: ["ready"]);
        return services;
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention();

    /// <summary>
    /// RabbitMQ via MassTransit with the EF Core transactional outbox: messages are written to the database in the
    /// same transaction as the state change and delivered to the broker after commit.
    /// </summary>
    public static IServiceCollection AddCrawlerMessaging(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<IBusRegistrationConfigurator>? configureConsumers = null)
    {
        var rabbit = configuration.GetSection(RabbitMqOptions.SectionName).Get<RabbitMqOptions>() ?? new RabbitMqOptions();

        // Every message of a job carries the JobId as CorrelationId, so it shows up in broker tools and logs.
        MessageCorrelation.UseCorrelationId<CrawlPageRequested>(m => m.JobId);

        services.AddMassTransit(x =>
        {
            x.SetKebabCaseEndpointNameFormatter();

            x.AddEntityFrameworkOutbox<CrawlerDbContext>(o =>
            {
                o.UsePostgres();
                o.UseBusOutbox();
                o.IsolationLevel = IsolationLevel.ReadCommitted;
                o.QueryDelay = TimeSpan.FromSeconds(1);
            });

            configureConsumers?.Invoke(x);

            x.UsingRabbitMq((context, cfg) =>
            {
                cfg.Host(rabbit.Host, rabbit.VirtualHost, h =>
                {
                    h.Username(rabbit.Username);
                    h.Password(rabbit.Password);
                });
                cfg.ConfigureEndpoints(context);
            });
        });

        return services;
    }
}

using Crawler.Infrastructure;
using Crawler.Infrastructure.Crawling;
using Crawler.Infrastructure.Observability;
using Crawler.Worker.Crawling;
using MassTransit;

var builder = WebApplication.CreateBuilder(args);

builder.AddStructuredLogging();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddCrawlerPersistence(builder.Configuration);
builder.Services.AddCrawlerMessaging(builder.Configuration, x =>
    x.AddConsumer<CrawlPageConsumer, CrawlPageConsumerDefinition>());
builder.Services.AddPageFetcher();
builder.Services.AddScoped<CrawlPageHandler>();

var app = builder.Build();
app.MapCrawlerHealthChecks();
app.Run();

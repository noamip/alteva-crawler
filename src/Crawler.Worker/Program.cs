using Crawler.Infrastructure;
using Crawler.Infrastructure.Crawling;
using Crawler.Infrastructure.Observability;
using Crawler.Worker.Crawling;

var builder = WebApplication.CreateBuilder(args);

builder.AddStructuredLogging();
builder.Services.AddCrawlerPersistence(builder.Configuration);
builder.Services.AddCrawlerMessaging(builder.Configuration, x => x.AddCrawlConsumers());
builder.Services.AddPageFetcher();
builder.Services.AddCrawlServices();

var app = builder.Build();
app.MapCrawlerHealthChecks();
app.Run();

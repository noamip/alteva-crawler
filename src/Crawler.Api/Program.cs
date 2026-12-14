using System.Text.Json.Serialization;
using Crawler.Api.Jobs;
using Crawler.Infrastructure;
using Crawler.Infrastructure.Observability;
using Crawler.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddStructuredLogging();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.Configure<CrawlOptions>(builder.Configuration.GetSection(CrawlOptions.SectionName));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddCrawlerPersistence(builder.Configuration);
builder.Services.AddCrawlerMessaging(builder.Configuration);
builder.Services.AddScoped<JobCommands>();
builder.Services.AddScoped<JobQueries>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<CrawlerDbContext>().Database.MigrateAsync();
}

app.MapJobEndpoints();
app.MapCrawlerHealthChecks();

app.Run();

public partial class Program;

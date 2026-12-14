using System.Text.Json.Serialization;
using Crawler.Api.Jobs;
using Crawler.Infrastructure;
using Crawler.Infrastructure.Observability;
using Crawler.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.AddStructuredLogging();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
// Swashbuckle 6 builds schemas from the MVC JSON options, so enums must be strings there too to match responses.
builder.Services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.Configure<CrawlOptions>(builder.Configuration.GetSection(CrawlOptions.SectionName));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddCrawlerPersistence(builder.Configuration);
builder.Services.AddCrawlerMessaging(builder.Configuration);
builder.Services.AddScoped<JobCommands>();
builder.Services.AddScoped<JobQueries>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o => o.SwaggerDoc("v1", new OpenApiInfo
{
    Title = "Crawl API",
    Version = "v1",
    Description = "Create crawl jobs, follow their progress and read the discovered page tree.",
}));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<CrawlerDbContext>().Database.MigrateAsync();
}

// Enabled in every environment on purpose: this is a local demo, and reviewers run it via Docker (Production).
app.UseSwagger();
app.UseSwaggerUI();

app.MapJobEndpoints();
app.MapCrawlerHealthChecks();

app.Run();

public partial class Program;

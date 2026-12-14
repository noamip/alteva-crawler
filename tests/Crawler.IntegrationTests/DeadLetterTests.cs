using System.Data;
using Crawler.Contracts;
using Crawler.Domain.Jobs;
using Crawler.Domain.Pages;
using Crawler.Infrastructure.Crawling;
using Crawler.Infrastructure.Persistence;
using Crawler.Worker.Crawling;
using MassTransit;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Crawler.IntegrationTests;

/// <summary>
/// Runs the worker's real MassTransit consumers (same registrations, retry policy and EF outbox as production) on the
/// in-memory transport, against PostgreSQL.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class DeadLetterTests(PostgresFixture postgres)
{
    private const string FailingChild = "https://site.test/about.html";

    /// <summary>Simulates a bug: throws a non-transient exception for one URL, so its message is not retried.</summary>
    private sealed class FailingFetcher(IPageFetcher inner, string failingUrl) : IPageFetcher
    {
        public Task<FetchResult> FetchAsync(Uri url, string startingHost, CancellationToken cancellationToken) =>
            url.AbsoluteUri == failingUrl
                ? throw new InvalidOperationException("Parser crashed on this page")
                : inner.FetchAsync(url, startingHost, cancellationToken);
    }

    [Fact]
    public async Task Dead_lettered_child_page_is_marked_failed_and_the_job_completes()
    {
        var root = await new CrawlHarness(postgres).CreateJobAsync("https://site.test/", maxDepth: 1);
        await using var provider = BuildWorker(failingUrl: FailingChild);
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        await harness.Bus.Publish(root);
        var job = await WaitForTerminalJobAsync(root.JobId);

        Assert.Equal(CrawlJobStatus.Completed, job.Status);
        Assert.True(await harness.Consumed.Any<Fault<CrawlPageRequested>>());

        await using var db = postgres.CreateDbContext();
        var pages = await db.Pages.Where(p => p.JobId == root.JobId).ToDictionaryAsync(p => p.Url);
        var failed = pages[FailingChild];
        Assert.Equal(CrawlPageStatus.Failed, failed.Status);
        Assert.Equal("Dead-lettered: Parser crashed on this page", failed.Error);
        Assert.Equal(CrawlPageStatus.Crawled, pages["https://site.test/"].Status);
        Assert.DoesNotContain(pages.Values, p => p.Status == CrawlPageStatus.Queued);
    }

    [Fact]
    public async Task Dead_lettered_start_page_fails_the_job()
    {
        var root = await new CrawlHarness(postgres).CreateJobAsync("https://site.test/", maxDepth: 1);
        await using var provider = BuildWorker(failingUrl: "https://site.test/");
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        await harness.Bus.Publish(root);
        var job = await WaitForTerminalJobAsync(root.JobId);

        Assert.Equal(CrawlJobStatus.Failed, job.Status);
        Assert.Equal("Start page could not be processed: Dead-lettered: Parser crashed on this page", job.FailureReason);
    }

    [Fact]
    public async Task Fault_for_an_unknown_page_is_ignored_without_failing()
    {
        await using var provider = BuildWorker(failingUrl: "none");
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        var unknown = new CrawlPageRequested(Guid.NewGuid(), Guid.NewGuid(), "https://site.test/", 0);
        await harness.Bus.Publish(unknown);

        // The crawl consumer rejects it (UnknownPageException) → fault → the fault consumer logs and returns.
        Assert.True(await harness.Consumed.Any<Fault<CrawlPageRequested>>());
        Assert.False(await harness.Published.Any<Fault<Fault<CrawlPageRequested>>>());
    }

    [Fact]
    public async Task Redelivered_fault_does_not_change_an_already_failed_page()
    {
        var root = await new CrawlHarness(postgres).CreateJobAsync("https://site.test/", maxDepth: 1);
        await using var provider = BuildWorker(failingUrl: FailingChild);
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();
        await harness.Bus.Publish(root);
        var completedAt = (await WaitForTerminalJobAsync(root.JobId)).CompletedAt;

        // Publish the same fault again, as an at-least-once broker might.
        var fault = (await harness.Consumed.SelectAsync<Fault<CrawlPageRequested>>().First()).Context.Message;
        await harness.Bus.Publish(fault);
        await WaitUntilAsync(() => harness.Consumed.Select<Fault<CrawlPageRequested>>().Count() >= 2);
        await harness.InactivityTask;

        await using var db = postgres.CreateDbContext();
        var job = await db.Jobs.SingleAsync(j => j.Id == root.JobId);
        Assert.Equal(CrawlJobStatus.Completed, job.Status);
        Assert.Equal(completedAt, job.CompletedAt);
        Assert.Equal(1, await db.Pages.CountAsync(p => p.JobId == root.JobId && p.Status == CrawlPageStatus.Failed && p.Error!.StartsWith("Dead-lettered")));
    }

    private ServiceProvider BuildWorker(string failingUrl) =>
        new ServiceCollection()
            .AddLogging()
            .AddDbContext<CrawlerDbContext>(o => o.UseNpgsql(postgres.ConnectionString).UseSnakeCaseNamingConvention())
            .AddSingleton<IPageFetcher>(new FailingFetcher(
                new HttpPageFetcher(new HttpClient(new FixtureSiteHandler())), failingUrl))
            .AddCrawlServices()
            .AddMassTransitTestHarness(x =>
            {
                x.AddEntityFrameworkOutbox<CrawlerDbContext>(o =>
                {
                    o.UsePostgres();
                    o.IsolationLevel = IsolationLevel.ReadCommitted;
                });
                x.AddCrawlConsumers();
            })
            .BuildServiceProvider(validateScopes: true);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the condition.");
            await Task.Delay(50);
        }
    }

    private async Task<CrawlJob> WaitForTerminalJobAsync(Guid jobId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            await using var db = postgres.CreateDbContext();
            var job = await db.Jobs.AsNoTracking().SingleAsync(j => j.Id == jobId);
            if (job.IsTerminal || DateTime.UtcNow > deadline)
            {
                return job;
            }

            await Task.Delay(100);
        }
    }
}

using Crawler.Domain.Jobs;
using Crawler.Domain.Pages;
using Crawler.Worker.Crawling;
using Microsoft.EntityFrameworkCore;

namespace Crawler.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class CrawlPipelineTests(PostgresFixture postgres)
{
    private const string SiteRoot = "https://site.test/";

    [Fact]
    public async Task Crawls_fixture_site_to_max_depth()
    {
        var harness = new CrawlHarness(postgres);
        var root = await harness.CreateJobAsync(SiteRoot, maxDepth: 2);

        await harness.RunToCompletionAsync(root);

        var job = await harness.GetJobAsync(root.JobId);
        Assert.Equal(CrawlJobStatus.Completed, job.Status);
        Assert.NotNull(job.StartedAt);
        Assert.NotNull(job.CompletedAt);
        Assert.False(job.PageLimitReached);

        var pages = (await harness.GetPagesAsync(root.JobId)).ToDictionary(p => p.Url);
        Assert.Equal(
            new[]
            {
                "https://site.test/",
                "https://site.test/about.html",
                "https://site.test/files/report.pdf",
                "https://site.test/missing.html",
                "https://site.test/products/",
                "https://site.test/products/item-1.html",
            },
            pages.Keys.Order());

        // index.html: 5 distinct http(s) links (the #team duplicate, mailto:, tel: and javascript: are ignored), 4 internal.
        var home = pages[SiteRoot];
        Assert.Equal(CrawlPageStatus.Crawled, home.Status);
        Assert.Equal(5, home.LinkCount);
        Assert.Equal(4, home.InternalLinkCount);
        Assert.Equal(0.8, home.DomainLinkRatio, precision: 10);

        // about.html links to www.site.test, which counts as the same site.
        Assert.Equal(2d / 3, pages["https://site.test/about.html"].DomainLinkRatio, precision: 10);

        // <base href> is honored and the parent → child edge is stored.
        var item = pages["https://site.test/products/item-1.html"];
        Assert.Equal(pages["https://site.test/products/"].Id, item.ParentPageId);
        Assert.Equal(2, item.Depth);

        Assert.Equal(CrawlPageStatus.Skipped, pages["https://site.test/files/report.pdf"].Status);
        Assert.Equal(CrawlPageStatus.Failed, pages["https://site.test/missing.html"].Status);
        Assert.Equal(404, pages["https://site.test/missing.html"].HttpStatusCode);
        Assert.DoesNotContain("https://site.test/deep.html", pages.Keys);
    }

    [Fact]
    public async Task Follows_redirects_and_records_final_urls()
    {
        var harness = new CrawlHarness(postgres);
        var root = await harness.CreateJobAsync("https://site.test/redirects.html", maxDepth: 2);

        await harness.RunToCompletionAsync(root);

        Assert.Equal(CrawlJobStatus.Completed, (await harness.GetJobAsync(root.JobId)).Status);
        var pages = (await harness.GetPagesAsync(root.JobId)).ToDictionary(p => p.Url);

        // 308 trailing-slash redirect is followed and the final URL is stored.
        var products = pages["https://site.test/products"];
        Assert.Equal(CrawlPageStatus.Crawled, products.Status);
        Assert.Equal("https://site.test/products/", products.FinalUrl);

        // Relative links resolve against the final URL: docs/ + intro.html = /docs/intro.html.
        var docs = pages["https://site.test/docs"];
        Assert.Equal("https://site.test/docs/", docs.FinalUrl);
        Assert.Equal(docs.Id, pages["https://site.test/docs/intro.html"].ParentPageId);
        Assert.DoesNotContain("https://site.test/intro.html", pages.Keys);

        // The docs page links to "./" = its own final URL /docs/; that must not be queued as a second page.
        Assert.DoesNotContain("https://site.test/docs/", pages.Keys);
        Assert.Equal(
            ["https://site.test/about.html"],
            pages.Values.Where(p => p.Error?.StartsWith("Duplicate:") == true).Select(p => p.Url));

        // /old-about.html redirects to /about.html, which is also linked directly: crawled once, the other is a duplicate.
        Assert.Equal(CrawlPageStatus.Crawled, pages["https://site.test/old-about.html"].Status);
        var about = pages["https://site.test/about.html"];
        Assert.Equal(CrawlPageStatus.Skipped, about.Status);
        Assert.StartsWith("Duplicate", about.Error);

        // A link to a URL that is already some page's redirect target is not queued again
        // (about.html links to www.site.test/products/, the final URL of /products).
        Assert.DoesNotContain("https://site.test/products/", pages.Keys);

        // Loop fails (not retried: the message completes normally), off-domain redirect is skipped.
        Assert.Equal(CrawlPageStatus.Failed, pages["https://site.test/loop-a"].Status);
        Assert.StartsWith("Redirect loop", pages["https://site.test/loop-a"].Error);
        Assert.Equal(CrawlPageStatus.Skipped, pages["https://site.test/offsite"].Status);
        Assert.StartsWith("Redirected off-domain", pages["https://site.test/offsite"].Error);
    }

    [Fact]
    public async Task Duplicate_delivery_does_not_create_duplicate_rows()
    {
        var harness = new CrawlHarness(postgres);
        var root = await harness.CreateJobAsync(SiteRoot, maxDepth: 1);

        await harness.DeliverAsync(root);
        var pagesAfterFirst = (await harness.GetPagesAsync(root.JobId)).Count;
        var linksAfterFirst = await harness.CountLinksAsync(root.JobId);
        var messagesAfterFirst = harness.PendingMessages;

        await harness.DeliverAsync(root); // redelivery of the same message

        Assert.Equal(pagesAfterFirst, (await harness.GetPagesAsync(root.JobId)).Count);
        Assert.Equal(linksAfterFirst, await harness.CountLinksAsync(root.JobId));
        Assert.Equal(messagesAfterFirst, harness.PendingMessages);
    }

    [Fact]
    public async Task Concurrent_duplicate_deliveries_are_processed_once()
    {
        var harness = new CrawlHarness(postgres);
        var root = await harness.CreateJobAsync(SiteRoot, maxDepth: 1);

        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => harness.DeliverAsync(root)));

        var pages = await harness.GetPagesAsync(root.JobId);
        Assert.Equal(5, pages.Count); // root + 4 internal links
        Assert.Equal(5, await harness.CountLinksAsync(root.JobId));
        Assert.Equal(4, harness.PendingMessages);
    }

    [Fact]
    public async Task Stops_queuing_pages_at_the_page_limit()
    {
        var harness = new CrawlHarness(postgres);
        var root = await harness.CreateJobAsync(SiteRoot, maxDepth: 5, maxPages: 3);

        await harness.RunToCompletionAsync(root);

        Assert.Equal(3, (await harness.GetPagesAsync(root.JobId)).Count);
        var job = await harness.GetJobAsync(root.JobId);
        Assert.Equal(CrawlJobStatus.Completed, job.Status);
        Assert.True(job.PageLimitReached);
    }

    [Fact]
    public async Task Max_depth_zero_crawls_only_the_start_page()
    {
        var harness = new CrawlHarness(postgres);
        var root = await harness.CreateJobAsync(SiteRoot, maxDepth: 0);

        await harness.RunToCompletionAsync(root);

        var page = Assert.Single(await harness.GetPagesAsync(root.JobId));
        Assert.Equal(5, page.LinkCount);
        Assert.Equal(CrawlJobStatus.Completed, (await harness.GetJobAsync(root.JobId)).Status);
    }

    [Fact]
    public async Task Fails_the_job_when_the_start_page_cannot_be_fetched()
    {
        var harness = new CrawlHarness(postgres);
        var root = await harness.CreateJobAsync("https://site.test/does-not-exist.html");

        await harness.RunToCompletionAsync(root);

        var job = await harness.GetJobAsync(root.JobId);
        Assert.Equal(CrawlJobStatus.Failed, job.Status);
        Assert.Contains("404", job.FailureReason);
    }

    [Theory]
    [InlineData("https://site.test/api/data.json", "Start page was not crawled: Not HTML (application/json)")]
    [InlineData("https://site.test/offsite", "Start page was not crawled: Redirected off-domain to https://elsewhere.test/")]
    public async Task Fails_the_job_when_the_start_page_is_skipped(string url, string expectedReason)
    {
        var harness = new CrawlHarness(postgres);
        var root = await harness.CreateJobAsync(url);

        await harness.RunToCompletionAsync(root);

        var job = await harness.GetJobAsync(root.JobId);
        Assert.Equal(CrawlJobStatus.Failed, job.Status);
        Assert.Equal(expectedReason, job.FailureReason);
        Assert.Equal(CrawlPageStatus.Skipped, Assert.Single(await harness.GetPagesAsync(root.JobId)).Status);
    }

    [Fact]
    public async Task Canceled_job_does_not_crawl_further_pages()
    {
        var harness = new CrawlHarness(postgres);
        var root = await harness.CreateJobAsync(SiteRoot);
        await using (var db = postgres.CreateDbContext())
        {
            var job = await db.Jobs.SingleAsync(j => j.Id == root.JobId);
            job.TryCancel(DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }

        await harness.RunToCompletionAsync(root);

        var page = Assert.Single(await harness.GetPagesAsync(root.JobId));
        Assert.Equal(CrawlPageStatus.Skipped, page.Status);
        Assert.Equal(CrawlJobStatus.Canceled, (await harness.GetJobAsync(root.JobId)).Status);
    }

    [Fact]
    public async Task Unknown_page_is_rejected_as_poison()
    {
        var harness = new CrawlHarness(postgres);

        await Assert.ThrowsAsync<UnknownPageException>(() =>
            harness.DeliverAsync(new(Guid.NewGuid(), Guid.NewGuid(), "https://site.test/", 0)));
    }
}

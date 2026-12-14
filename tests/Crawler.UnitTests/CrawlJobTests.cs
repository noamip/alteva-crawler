using Crawler.Domain.Jobs;
using Crawler.Domain.Links;
using Crawler.Domain.Pages;

namespace Crawler.UnitTests;

public class CrawlJobTests
{
    private static CrawlJob NewJob(string url = "https://example.com/") =>
        CrawlJob.Create(new Uri(url), maxDepth: 2, maxPages: 200, DateTimeOffset.UtcNow);

    [Theory]
    [InlineData("https://www.example.com/a?b=1", "https://example.com/a?b=1")]
    [InlineData("https://example.com/a", "https://example.com/a")]
    public void Maps_www_variant_onto_the_starting_host(string url, string expected)
    {
        Assert.Equal(expected, NewJob().ToCrawlUrl(new Uri(url)).AbsoluteUri);
    }

    [Fact]
    public void Follows_the_status_lifecycle()
    {
        var job = NewJob();
        Assert.Equal(CrawlJobStatus.Pending, job.Status);

        job.MarkRunning(DateTimeOffset.UtcNow);
        Assert.Equal(CrawlJobStatus.Running, job.Status);
        Assert.NotNull(job.StartedAt);

        job.Complete(DateTimeOffset.UtcNow);
        Assert.Equal(CrawlJobStatus.Completed, job.Status);
        Assert.NotNull(job.CompletedAt);
    }

    [Fact]
    public void Cannot_cancel_or_finish_a_finished_job()
    {
        var job = NewJob();
        job.Fail("boom", DateTimeOffset.UtcNow);

        Assert.False(job.TryCancel(DateTimeOffset.UtcNow));
        Assert.Throws<InvalidOperationException>(() => job.Complete(DateTimeOffset.UtcNow));
        Assert.Equal("boom", job.FailureReason);
    }

    [Fact]
    public void Cancel_while_pending_leaves_StartedAt_null()
    {
        var job = NewJob();

        Assert.True(job.TryCancel(Now));

        Assert.Equal(CrawlJobStatus.Canceled, job.Status);
        Assert.Null(job.StartedAt);
        Assert.Equal(Now, job.CompletedAt);
    }

    [Fact]
    public void Can_cancel_a_pending_job()
    {
        var job = NewJob();
        Assert.True(job.TryCancel(DateTimeOffset.UtcNow));
        Assert.Equal(CrawlJobStatus.Canceled, job.Status);
    }

    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static CrawlPage StartPage(CrawlJob job) => CrawlPage.Discover(job.Id, null, new Uri(job.Url), 0, Now);

    [Fact]
    public void Skipped_start_page_fails_the_job_with_its_reason()
    {
        var job = NewJob();
        var page = StartPage(job);
        page.MarkSkipped(200, "Not HTML (application/json)", Now);

        job.FailIfStartPageNotCrawled(page, Now);

        Assert.Equal(CrawlJobStatus.Failed, job.Status);
        Assert.Equal("Start page was not crawled: Not HTML (application/json)", job.FailureReason);
    }

    [Fact]
    public void Failed_start_page_fails_the_job_with_its_reason()
    {
        var job = NewJob();
        var page = StartPage(job);
        page.MarkFailed(404, "HTTP 404", Now);

        job.FailIfStartPageNotCrawled(page, Now);

        Assert.Equal("Start page could not be fetched: HTTP 404", job.FailureReason);
    }

    [Fact]
    public void Dead_lettered_start_page_fails_the_job_as_a_processing_failure()
    {
        var job = NewJob();
        var page = StartPage(job);
        page.MarkFailed(null, "Dead-lettered: Parser crashed", Now);

        job.FailIfStartPageNotCrawled(page, Now, deadLettered: true);

        Assert.Equal("Start page could not be processed: Dead-lettered: Parser crashed", job.FailureReason);
    }

    [Fact]
    public void Crawled_start_page_or_skipped_child_page_leaves_the_job_running()
    {
        var job = NewJob();
        job.MarkRunning(Now);
        var root = StartPage(job);
        root.MarkCrawled(new Uri(job.Url), 200, PageLinkAnalyzer.Analyze(new Uri(job.Url), [], job.StartingHost), Now);
        var child = CrawlPage.Discover(job.Id, root.Id, new Uri("https://example.com/a.pdf"), 1, Now);
        child.MarkSkipped(200, "Not HTML (application/pdf)", Now);

        job.FailIfStartPageNotCrawled(root, Now);
        job.FailIfStartPageNotCrawled(child, Now);

        Assert.Equal(CrawlJobStatus.Running, job.Status);
    }

    [Fact]
    public void Start_page_skipped_after_cancel_keeps_the_job_canceled()
    {
        var job = NewJob();
        job.TryCancel(Now);
        var page = StartPage(job);
        page.MarkSkipped(null, "Job is Canceled", Now);

        job.FailIfStartPageNotCrawled(page, Now);

        Assert.Equal(CrawlJobStatus.Canceled, job.Status);
    }
}

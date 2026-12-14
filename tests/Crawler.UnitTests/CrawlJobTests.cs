using Crawler.Domain.Jobs;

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
    public void Can_cancel_a_pending_job()
    {
        var job = NewJob();
        Assert.True(job.TryCancel(DateTimeOffset.UtcNow));
        Assert.Equal(CrawlJobStatus.Canceled, job.Status);
    }
}

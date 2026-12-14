using Crawler.Domain.Links;
using Crawler.Domain.Pages;

namespace Crawler.Domain.Jobs;

public sealed class CrawlJob
{
    private CrawlJob()
    {
    }

    public Guid Id { get; private set; }
    public string Url { get; private set; } = null!;
    public string StartingHost { get; private set; } = null!;
    public int MaxDepth { get; private set; }
    public int MaxPages { get; private set; }
    public CrawlJobStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public string? FailureReason { get; private set; }

    /// <summary>True when internal links were left uncrawled because the job hit <see cref="MaxPages"/>.</summary>
    public bool PageLimitReached { get; private set; }

    public bool IsTerminal => Status is CrawlJobStatus.Completed or CrawlJobStatus.Failed or CrawlJobStatus.Canceled;

    public static CrawlJob Create(Uri normalizedUrl, int maxDepth, int maxPages, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxDepth);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPages, 1);

        return new CrawlJob
        {
            Id = Guid.NewGuid(),
            Url = normalizedUrl.AbsoluteUri,
            StartingHost = normalizedUrl.Host,
            MaxDepth = maxDepth,
            MaxPages = maxPages,
            Status = CrawlJobStatus.Pending,
            CreatedAt = now,
        };
    }

    public bool IsSameSite(Uri url) => UrlNormalizer.IsSameSite(url, StartingHost);

    /// <summary>
    /// Maps a same-site URL onto the starting host (e.g. www.example.com/a → example.com/a) so that one page
    /// reachable under both hosts is queued only once.
    /// </summary>
    public Uri ToCrawlUrl(Uri sameSiteUrl) =>
        string.Equals(sameSiteUrl.Host, StartingHost, StringComparison.OrdinalIgnoreCase)
            ? sameSiteUrl
            : new UriBuilder(sameSiteUrl) { Host = StartingHost }.Uri;

    public void MarkRunning(DateTimeOffset now)
    {
        if (Status != CrawlJobStatus.Pending)
        {
            return;
        }

        Status = CrawlJobStatus.Running;
        StartedAt = now;
    }

    public void MarkPageLimitReached() => PageLimitReached = true;

    /// <summary>
    /// A job is only useful if its start page was crawled: when the start page ends Failed or Skipped (not HTML,
    /// off-domain or refused redirect …), the whole job fails with the page's reason.
    /// <paramref name="deadLettered"/> marks a processing failure (message dead-lettered) rather than a fetch failure.
    /// Does nothing for other pages or when the job already finished (e.g. canceled).
    /// </summary>
    public void FailIfStartPageNotCrawled(CrawlPage page, DateTimeOffset now, bool deadLettered = false)
    {
        if (!page.IsRoot || IsTerminal)
        {
            return;
        }

        switch (page.Status)
        {
            case CrawlPageStatus.Failed:
                var failure = deadLettered ? "could not be processed" : "could not be fetched";
                Fail($"Start page {failure}: {page.Error}", now);
                break;
            case CrawlPageStatus.Skipped:
                Fail($"Start page was not crawled: {page.Error}", now);
                break;
        }
    }

    public void Complete(DateTimeOffset now) => Finish(CrawlJobStatus.Completed, now, failureReason: null);

    public void Fail(string reason, DateTimeOffset now) => Finish(CrawlJobStatus.Failed, now, reason);

    /// <summary>Returns false when the job has already finished and cannot be canceled.</summary>
    public bool TryCancel(DateTimeOffset now)
    {
        if (IsTerminal)
        {
            return false;
        }

        Finish(CrawlJobStatus.Canceled, now, failureReason: null);
        return true;
    }

    private void Finish(CrawlJobStatus status, DateTimeOffset now, string? failureReason)
    {
        if (IsTerminal)
        {
            throw new InvalidOperationException($"Job {Id} is already {Status}.");
        }

        // StartedAt is only set by MarkRunning: a job canceled (or failed) before any page was processed never started.
        Status = status;
        CompletedAt = now;
        FailureReason = Reason.Truncate(failureReason);
    }
}

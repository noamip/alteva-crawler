namespace Crawler.Worker.Crawling;

/// <summary>The message points to a page that does not exist. Not transient: the message goes to the dead-letter queue.</summary>
public sealed class UnknownPageException(Guid jobId, Guid pageId)
    : Exception($"Page {pageId} of job {jobId} does not exist.");

using Crawler.Domain.Links;

namespace Crawler.Domain.Pages;

/// <summary>An outgoing link found on a crawled page.</summary>
public sealed class PageLink
{
    private PageLink()
    {
    }

    public long Id { get; private set; }
    public Guid PageId { get; private set; }
    public string Url { get; private set; } = null!;
    public byte[] UrlHash { get; private set; } = null!;
    public bool IsInternal { get; private set; }

    public static PageLink From(Guid pageId, AnalyzedLink link) => new()
    {
        PageId = pageId,
        Url = link.Url.AbsoluteUri,
        UrlHash = Links.UrlHash.Of(link.Url),
        IsInternal = link.IsInternal,
    };
}

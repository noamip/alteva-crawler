namespace Crawler.Domain.Links;

public static class DomainLinkRatio
{
    /// <summary>Internal links / all outgoing links. A page with no outgoing links has a ratio of 0.</summary>
    public static double Calculate(int internalLinks, int totalLinks)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(internalLinks);
        ArgumentOutOfRangeException.ThrowIfNegative(totalLinks);
        if (internalLinks > totalLinks)
        {
            throw new ArgumentException("Internal links cannot exceed total links.", nameof(internalLinks));
        }

        return totalLinks == 0 ? 0 : (double)internalLinks / totalLinks;
    }
}

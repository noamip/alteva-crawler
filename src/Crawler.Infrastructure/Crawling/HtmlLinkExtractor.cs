using AngleSharp.Html.Parser;

namespace Crawler.Infrastructure.Crawling;

public sealed record ExtractedLinks(Uri BaseUri, IReadOnlyList<string> Hrefs);

public static class HtmlLinkExtractor
{
    private static readonly HtmlParser Parser = new();

    /// <summary>
    /// Returns the raw href values of all &lt;a&gt; and &lt;area&gt; elements and the URL they are relative to
    /// (the page URL, or &lt;base href&gt; when the page declares one).
    /// </summary>
    public static ExtractedLinks Extract(string html, Uri pageUri)
    {
        using var document = Parser.ParseDocument(html);

        var baseHref = document.QuerySelector("base[href]")?.GetAttribute("href");
        var baseUri = baseHref is not null && Uri.TryCreate(pageUri, baseHref, out var declared) ? declared : pageUri;

        var hrefs = document.QuerySelectorAll("a[href], area[href]")
            .Select(e => e.GetAttribute("href")!)
            .ToList();

        return new ExtractedLinks(baseUri, hrefs);
    }
}

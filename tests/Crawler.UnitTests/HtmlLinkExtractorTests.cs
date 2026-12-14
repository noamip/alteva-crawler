using Crawler.Infrastructure.Crawling;

namespace Crawler.UnitTests;

public class HtmlLinkExtractorTests
{
    [Fact]
    public void Extracts_anchor_and_area_hrefs()
    {
        const string html = """
            <html><body>
              <a href="/one">One</a>
              <a>No href</a>
              <map><area href="two.html"></map>
              <link href="/style.css" rel="stylesheet">
            </body></html>
            """;

        var result = HtmlLinkExtractor.Extract(html, new Uri("https://example.com/dir/page"));

        Assert.Equal(["/one", "two.html"], result.Hrefs);
        Assert.Equal(new Uri("https://example.com/dir/page"), result.BaseUri);
    }

    [Fact]
    public void Uses_base_href_when_present()
    {
        const string html = """<html><head><base href="/docs/"></head><body><a href="x">x</a></body></html>""";

        var result = HtmlLinkExtractor.Extract(html, new Uri("https://example.com/a/b"));

        Assert.Equal(new Uri("https://example.com/docs/"), result.BaseUri);
    }
}

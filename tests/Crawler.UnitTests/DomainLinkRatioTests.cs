using Crawler.Domain.Links;

namespace Crawler.UnitTests;

public class DomainLinkRatioTests
{
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 4, 0)]
    [InlineData(4, 4, 1)]
    [InlineData(3, 4, 0.75)]
    [InlineData(1, 3, 1d / 3)]
    public void Calculates_internal_over_total(int internalLinks, int total, double expected)
    {
        Assert.Equal(expected, DomainLinkRatio.Calculate(internalLinks, total), precision: 10);
    }

    [Fact]
    public void Rejects_more_internal_links_than_total()
    {
        Assert.Throws<ArgumentException>(() => DomainLinkRatio.Calculate(5, 4));
    }

    [Fact]
    public void Analyzer_dedupes_links_and_ignores_non_http_schemes()
    {
        var hrefs = new[]
        {
            "/a", "/a#top", "https://example.com/a", // same page three times
            "https://www.example.com/b",              // internal (www ignored)
            "https://other.com/",                     // external
            "mailto:x@example.com", "tel:123", "javascript:void(0)", "", // ignored
        };

        var analysis = PageLinkAnalyzer.Analyze(new Uri("https://example.com/"), hrefs, "example.com");

        Assert.Equal(3, analysis.TotalCount);
        Assert.Equal(2, analysis.InternalCount);
        Assert.Equal(2d / 3, analysis.DomainLinkRatio, precision: 10);
    }

    [Fact]
    public void Analyzer_returns_zero_ratio_for_page_without_links()
    {
        var analysis = PageLinkAnalyzer.Analyze(new Uri("https://example.com/"), ["mailto:a@b.c"], "example.com");

        Assert.Equal(0, analysis.TotalCount);
        Assert.Equal(0, analysis.DomainLinkRatio);
    }
}

using Crawler.Domain.Links;

namespace Crawler.UnitTests;

public class UrlNormalizerTests
{
    private static readonly Uri Page = new("https://example.com/docs/guide/index.html");

    [Theory]
    [InlineData("intro.html", "https://example.com/docs/guide/intro.html")]
    [InlineData("../api/", "https://example.com/docs/api/")]
    [InlineData("/about", "https://example.com/about")]
    [InlineData("//cdn.example.org/x", "https://cdn.example.org/x")]
    [InlineData("?page=2", "https://example.com/docs/guide/index.html?page=2")]
    public void Resolves_relative_links_against_the_page(string href, string expected)
    {
        Assert.True(UrlNormalizer.TryResolve(Page, href, out var url));
        Assert.Equal(expected, url.AbsoluteUri);
    }

    [Theory]
    [InlineData("#section", "https://example.com/docs/guide/index.html")]
    [InlineData("/about#team", "https://example.com/about")]
    [InlineData("https://example.com/a?x=1#y", "https://example.com/a?x=1")]
    public void Removes_fragments(string href, string expected)
    {
        Assert.True(UrlNormalizer.TryResolve(Page, href, out var url));
        Assert.Equal(expected, url.AbsoluteUri);
    }

    [Theory]
    [InlineData("HTTPS://EXAMPLE.com/Path", "https://example.com/Path")]
    [InlineData("https://example.com:443/a", "https://example.com/a")]
    [InlineData("http://example.com:80", "http://example.com/")]
    [InlineData("http://example.com:8080/a", "http://example.com:8080/a")]
    [InlineData("https://user:pw@example.com/a", "https://example.com/a")]
    [InlineData("  https://example.com/a  ", "https://example.com/a")]
    public void Normalizes_scheme_host_port_and_credentials(string input, string expected)
    {
        Assert.True(UrlNormalizer.TryNormalizeAbsolute(input, out var url));
        Assert.Equal(expected, url.AbsoluteUri);
    }

    [Theory]
    [InlineData("mailto:team@example.com")]
    [InlineData("tel:+1555123")]
    [InlineData("javascript:void(0)")]
    [InlineData("ftp://example.com/file")]
    [InlineData("data:text/html,hi")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Rejects_non_http_links(string? href)
    {
        Assert.False(UrlNormalizer.TryResolve(Page, href, out _));
    }

    [Theory]
    [InlineData("example.com", "https://example.com/")]
    [InlineData("www.example.com/docs?a=1#top", "https://www.example.com/docs?a=1")]
    [InlineData("//example.com/a", "https://example.com/a")]
    [InlineData("localhost:8080/a", "https://localhost:8080/a")]
    [InlineData("http://example.com", "http://example.com/")]
    public void Job_url_without_scheme_defaults_to_https(string input, string expected)
    {
        Assert.True(UrlNormalizer.TryNormalizeAbsolute(input, out var url));
        Assert.Equal(expected, url.AbsoluteUri);
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("ftp://example.com")]
    [InlineData("mailto:team@example.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///etc/passwd")]
    [InlineData("https://")]
    public void Rejects_invalid_job_urls(string input)
    {
        Assert.False(UrlNormalizer.TryNormalizeAbsolute(input, out _));
    }

    [Fact]
    public void Links_differing_only_by_fragment_normalize_to_the_same_url()
    {
        UrlNormalizer.TryResolve(Page, "/a#one", out var first);
        UrlNormalizer.TryResolve(Page, "https://EXAMPLE.com:443/a#two", out var second);
        Assert.Equal(first, second);
    }

    [Theory]
    [InlineData("https://example.com/x", "example.com", true)]
    [InlineData("https://www.example.com/x", "example.com", true)]
    [InlineData("https://example.com/x", "www.example.com", true)]
    [InlineData("https://blog.example.com/x", "example.com", false)]
    [InlineData("https://other.com/x", "example.com", false)]
    public void Same_site_ignores_www(string url, string startingHost, bool expected)
    {
        Assert.Equal(expected, UrlNormalizer.IsSameSite(new Uri(url), startingHost));
    }
}

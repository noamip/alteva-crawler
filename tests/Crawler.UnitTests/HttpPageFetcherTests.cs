using System.Net;
using System.Text;
using Crawler.Infrastructure.Crawling;

namespace Crawler.UnitTests;

public class HttpPageFetcherTests
{
    /// <summary>Answers requests from a URL → response table and records every URL requested.</summary>
    private sealed class FakeSite : HttpMessageHandler
    {
        private readonly Dictionary<string, Func<HttpResponseMessage>> _routes = new();
        public List<string> Requested { get; } = [];

        public FakeSite Html(string url, string body = "<a href='child'>x</a>", string mediaType = "text/html")
        {
            _routes[url] = () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, mediaType),
            };
            return this;
        }

        public FakeSite Redirect(string url, string location, HttpStatusCode status = HttpStatusCode.PermanentRedirect)
        {
            _routes[url] = () =>
            {
                var response = new HttpResponseMessage(status);
                response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
                return response;
            };
            return this;
        }

        /// <summary>200 text/html whose body comes from the given stream.</summary>
        public FakeSite HtmlBody(string url, Stream body)
        {
            _routes[url] = () =>
            {
                var content = new StreamContent(body);
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/html");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            };
            return this;
        }

        public FakeSite RedirectWithoutLocation(string url)
        {
            _routes[url] = () => new HttpResponseMessage(HttpStatusCode.Found);
            return this;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Requested.Add(url);
            var response = _routes.TryGetValue(url, out var route) ? route() : new HttpResponseMessage(HttpStatusCode.NotFound);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

    private static Task<FetchResult> Fetch(FakeSite site, string url, string startingHost = "site.test") =>
        new HttpPageFetcher(new HttpClient(site)).FetchAsync(new Uri(url), startingHost, CancellationToken.None);

    /// <summary>A body stream whose reads never complete (until canceled) or always throw.</summary>
    private sealed class BrokenStream(Exception? error = null) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (error is not null)
            {
                throw error;
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Body_that_never_completes_times_out()
    {
        var site = new FakeSite().HtmlBody("https://site.test/", new BrokenStream());
        var fetcher = new HttpPageFetcher(new HttpClient(site)) { PageTimeout = TimeSpan.FromMilliseconds(200) };

        var result = await fetcher.FetchAsync(new Uri("https://site.test/"), "site.test", CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("Timed out", Assert.IsType<FetchFailed>(result).Reason);
    }

    [Fact]
    public async Task Body_that_throws_IOException_fails_the_page()
    {
        var site = new FakeSite().HtmlBody("https://site.test/", new BrokenStream(new IOException("Connection reset by peer")));

        var failed = Assert.IsType<FetchFailed>(await Fetch(site, "https://site.test/"));

        Assert.Equal("Response could not be read: Connection reset by peer", failed.Reason);
    }

    [Fact]
    public async Task Body_that_throws_InvalidDataException_fails_the_page()
    {
        var site = new FakeSite().HtmlBody("https://site.test/", new BrokenStream(new InvalidDataException("Bad gzip header")));

        var failed = Assert.IsType<FetchFailed>(await Fetch(site, "https://site.test/"));

        Assert.StartsWith("Response could not be read", failed.Reason);
    }

    [Fact]
    public async Task Caller_cancellation_is_not_reported_as_a_timeout()
    {
        using var shutdown = new CancellationTokenSource();
        var site = new FakeSite().HtmlBody("https://site.test/", new BrokenStream());
        var fetch = new HttpPageFetcher(new HttpClient(site)).FetchAsync(new Uri("https://site.test/"), "site.test", shutdown.Token);

        shutdown.CancelAfter(100);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fetch.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.SeeOther)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    public async Task Follows_relative_trailing_slash_redirect(HttpStatusCode status)
    {
        var site = new FakeSite()
            .Redirect("https://site.test/author/Einstein", "/author/Einstein/", status)
            .Html("https://site.test/author/Einstein/");

        var result = await Fetch(site, "https://site.test/author/Einstein");

        var page = Assert.IsType<HtmlPage>(result);
        Assert.Equal("https://site.test/author/Einstein/", page.FinalUrl.AbsoluteUri);
    }

    [Fact]
    public async Task Same_host_https_to_http_redirect_is_upgraded_and_never_requested_over_http()
    {
        // quotes.toscrape.com: https://…/author/X → 308 http://…/author/X/
        var site = new FakeSite()
            .Redirect("https://site.test/author/X", "http://site.test/author/X/")
            .Html("https://site.test/author/X/");

        var result = await Fetch(site, "https://site.test/author/X");

        Assert.Equal("https://site.test/author/X/", Assert.IsType<HtmlPage>(result).FinalUrl.AbsoluteUri);
        Assert.DoesNotContain(site.Requested, u => u.StartsWith("http://"));
    }

    [Fact]
    public async Task Refuses_https_to_http_when_the_upgraded_url_redirects_back_to_http()
    {
        var site = new FakeSite()
            .Redirect("https://site.test/a", "http://site.test/a/")
            .Redirect("https://site.test/a/", "http://site.test/a/");

        var result = await Fetch(site, "https://site.test/a");

        var refused = Assert.IsType<RedirectRefused>(result);
        Assert.Contains("HTTPS → HTTP", refused.Reason);
        Assert.DoesNotContain(site.Requested, u => u.StartsWith("http://"));
    }

    [Fact]
    public async Task Refuses_https_to_http_redirect_to_another_host()
    {
        var site = new FakeSite().Redirect("https://site.test/a", "http://www.site.test/a");

        var refused = Assert.IsType<RedirectRefused>(await Fetch(site, "https://site.test/a"));

        Assert.Contains("HTTPS → HTTP", refused.Reason);
        Assert.Single(site.Requested);
    }

    [Fact]
    public async Task Off_domain_redirect_is_refused_without_requesting_the_other_site()
    {
        var site = new FakeSite().Redirect("https://site.test/go", "https://elsewhere.test/landing", HttpStatusCode.Found);

        var refused = Assert.IsType<RedirectRefused>(await Fetch(site, "https://site.test/go"));

        Assert.Contains("off-domain", refused.Reason);
        Assert.Equal(["https://site.test/go"], site.Requested);
    }

    [Fact]
    public async Task Same_site_www_redirect_is_followed()
    {
        var site = new FakeSite().Redirect("https://site.test/", "https://www.site.test/").Html("https://www.site.test/");

        Assert.IsType<HtmlPage>(await Fetch(site, "https://site.test/"));
    }

    [Fact]
    public async Task Redirect_loop_fails_with_a_clear_reason()
    {
        var site = new FakeSite()
            .Redirect("https://site.test/a", "/b", HttpStatusCode.Found)
            .Redirect("https://site.test/b", "/a", HttpStatusCode.Found);

        var failed = Assert.IsType<FetchFailed>(await Fetch(site, "https://site.test/a"));

        Assert.StartsWith("Redirect loop", failed.Reason);
        Assert.Equal(2, site.Requested.Count);
    }

    [Fact]
    public async Task More_than_five_redirects_fail()
    {
        var site = new FakeSite();
        for (var i = 0; i < 6; i++)
        {
            site.Redirect($"https://site.test/{i}", $"/{i + 1}", HttpStatusCode.Found);
        }

        site.Html("https://site.test/6");

        var failed = Assert.IsType<FetchFailed>(await Fetch(site, "https://site.test/0"));
        Assert.Equal("Too many redirects (more than 5)", failed.Reason);
    }

    [Fact]
    public async Task Exactly_five_redirects_are_followed()
    {
        var site = new FakeSite();
        for (var i = 0; i < 5; i++)
        {
            site.Redirect($"https://site.test/{i}", $"/{i + 1}", HttpStatusCode.Found);
        }

        site.Html("https://site.test/5");

        Assert.IsType<HtmlPage>(await Fetch(site, "https://site.test/0"));
    }

    [Theory]
    [InlineData("mailto:someone@site.test")]
    [InlineData("ftp://site.test/file")]
    public async Task Redirect_to_non_http_scheme_is_refused(string location)
    {
        var site = new FakeSite().Redirect("https://site.test/a", location, HttpStatusCode.Found);

        Assert.IsType<RedirectRefused>(await Fetch(site, "https://site.test/a"));
    }

    [Theory]
    [InlineData("Text/HTML")]
    [InlineData("TEXT/HTML")]
    [InlineData("Application/XHTML+XML")]
    public async Task Html_media_type_is_matched_case_insensitively(string mediaType)
    {
        var site = new FakeSite().Html("https://site.test/", mediaType: mediaType);

        Assert.IsType<HtmlPage>(await Fetch(site, "https://site.test/"));
    }

    [Fact]
    public async Task Non_html_media_type_is_not_html()
    {
        var site = new FakeSite().Html("https://site.test/", body: "{}", mediaType: "application/json");

        Assert.Equal("application/json", Assert.IsType<NonHtmlContent>(await Fetch(site, "https://site.test/")).ContentType);
    }

    [Fact]
    public async Task Redirect_without_location_fails()
    {
        var site = new FakeSite().RedirectWithoutLocation("https://site.test/a");

        var failed = Assert.IsType<FetchFailed>(await Fetch(site, "https://site.test/a"));

        Assert.Equal("HTTP 302 without a Location header", failed.Reason);
    }
}

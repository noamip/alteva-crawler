using System.Net;
using System.Net.Http.Headers;

namespace Crawler.IntegrationTests;

/// <summary>
/// Serves Fixtures/site/* for any host, like a tiny static web server, plus a few redirects.
/// Missing files return 404.
/// </summary>
public sealed class FixtureSiteHandler : HttpMessageHandler
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "Fixtures", "site");

    private static readonly Dictionary<string, (HttpStatusCode Status, string Location)> Redirects = new()
    {
        ["/products"] = (HttpStatusCode.PermanentRedirect, "/products/"),
        ["/docs"] = (HttpStatusCode.PermanentRedirect, "docs/"),
        ["/old-about.html"] = (HttpStatusCode.MovedPermanently, "https://site.test/about.html"),
        ["/loop-a"] = (HttpStatusCode.Found, "/loop-b"),
        ["/loop-b"] = (HttpStatusCode.Found, "/loop-a"),
        ["/offsite"] = (HttpStatusCode.Found, "https://elsewhere.test/"),
    };

    public int RequestCount;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref RequestCount);
        if (Redirects.TryGetValue(request.RequestUri!.AbsolutePath, out var redirect))
        {
            var response = new HttpResponseMessage(redirect.Status) { RequestMessage = request };
            response.Headers.Location = new Uri(redirect.Location, UriKind.RelativeOrAbsolute);
            return response;
        }

        var path = request.RequestUri!.AbsolutePath.TrimStart('/');
        if (path.Length == 0 || path.EndsWith('/'))
        {
            path += "index.html";
        }

        var file = Path.Combine(Root, path);
        if (!File.Exists(file))
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request };
        }

        var content = new ByteArrayContent(await File.ReadAllBytesAsync(file, cancellationToken));
        content.Headers.ContentType = new MediaTypeHeaderValue(Path.GetExtension(file) switch
        {
            ".html" => "text/html",
            ".json" => "application/json",
            _ => "application/pdf",
        });
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content, RequestMessage = request };
    }
}

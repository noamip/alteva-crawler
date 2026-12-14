using System.Net;
using System.Net.Http.Headers;

namespace Crawler.IntegrationTests;

/// <summary>Serves Fixtures/site/* for any host, like a tiny static web server. Missing files return 404.</summary>
public sealed class FixtureSiteHandler : HttpMessageHandler
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "Fixtures", "site");

    public int RequestCount;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref RequestCount);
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
        content.Headers.ContentType = new MediaTypeHeaderValue(
            Path.GetExtension(file) == ".html" ? "text/html" : "application/pdf");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content, RequestMessage = request };
    }
}

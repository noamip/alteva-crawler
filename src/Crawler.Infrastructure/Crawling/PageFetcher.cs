using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Crawler.Domain.Links;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using Polly.Timeout;

namespace Crawler.Infrastructure.Crawling;

public abstract record FetchResult(Uri FinalUrl);

public sealed record HtmlPage(Uri FinalUrl, int StatusCode, string Html) : FetchResult(FinalUrl);

public sealed record NonHtmlContent(Uri FinalUrl, int StatusCode, string ContentType) : FetchResult(FinalUrl);

/// <summary>A redirect the crawler chose not to follow (off-domain, HTTPS → HTTP, non-http scheme). Not an error.</summary>
public sealed record RedirectRefused(Uri FinalUrl, int StatusCode, string Reason) : FetchResult(FinalUrl);

public sealed record FetchFailed(Uri FinalUrl, int? StatusCode, string Reason) : FetchResult(FinalUrl);

public interface IPageFetcher
{
    /// <summary>
    /// Downloads a page, following redirects that stay within <paramref name="startingHost"/>'s site.
    /// Never throws for HTTP or network errors; they come back as <see cref="FetchFailed"/>.
    /// </summary>
    Task<FetchResult> FetchAsync(Uri url, string startingHost, CancellationToken cancellationToken);
}

public sealed class HttpPageFetcher(HttpClient http) : IPageFetcher
{
    private const int MaxHtmlBytes = 2 * 1024 * 1024;
    public const int MaxRedirects = 5;

    /// <summary>
    /// Upper bound for one page: every redirect hop and the body download. The per-request resilience timeouts only
    /// cover the time until response headers arrive, so without this a server that stalls while sending the body
    /// would block a consumer slot forever. Settable for tests.
    /// </summary>
    public TimeSpan PageTimeout { get; init; } = TimeSpan.FromSeconds(45);

    /// <summary>
    /// Redirects are followed here rather than by the handler so each hop can be checked: at most
    /// <see cref="MaxRedirects"/> hops, no loops, http(s) only, same site only, and never HTTPS → HTTP.
    /// A same-host HTTPS → HTTP redirect is upgraded to the HTTPS URL instead (a common proxy misconfiguration);
    /// if that also points back to HTTP, it is refused.
    /// </summary>
    public async Task<FetchResult> FetchAsync(Uri url, string startingHost, CancellationToken cancellationToken)
    {
        var current = url;
        var visited = new HashSet<string>(StringComparer.Ordinal) { url.AbsoluteUri };

        using var pageTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        pageTimeout.CancelAfter(PageTimeout);
        var token = pageTimeout.Token;

        try
        {
            for (var hops = 0; ; hops++)
            {
                using var response = await http.GetAsync(current, HttpCompletionOption.ResponseHeadersRead, token);
                var status = (int)response.StatusCode;

                if (!IsRedirect(response.StatusCode))
                {
                    return await ReadPageAsync(response, current, token);
                }

                var next = ResolveRedirect(current, response, startingHost, visited, out var refusal);
                if (next is null)
                {
                    return refusal!.IsFailure
                        ? new FetchFailed(current, status, refusal.Reason)
                        : new RedirectRefused(current, status, refusal.Reason);
                }

                if (hops + 1 > MaxRedirects)
                {
                    return new FetchFailed(current, status, $"Too many redirects (more than {MaxRedirects})");
                }

                visited.Add(next.AbsoluteUri);
                current = next;
            }
        }
        catch (HttpRequestException ex)
        {
            return new FetchFailed(current, (int?)ex.StatusCode, $"Request failed: {ex.Message}");
        }
        catch (TimeoutRejectedException)
        {
            return new FetchFailed(current, null, "Timed out");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Our page timeout fired (the caller's token was not canceled, e.g. not a shutdown).
            return new FetchFailed(current, null, "Timed out");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            // Connection dropped or body undecodable while reading (IOException covers HttpIOException).
            // A page result, not a poison message: the page is marked Failed instead of being dead-lettered.
            return new FetchFailed(current, null, $"Response could not be read: {ex.Message}");
        }
    }

    private sealed record Refusal(string Reason, bool IsFailure);

    private static bool IsRedirect(HttpStatusCode status) => status is HttpStatusCode.MovedPermanently
        or HttpStatusCode.Found or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    /// <summary>Returns the next URL to request, or null with the reason the redirect is not followed.</summary>
    private static Uri? ResolveRedirect(
        Uri current, HttpResponseMessage response, string startingHost, HashSet<string> visited, out Refusal? refusal)
    {
        refusal = null;
        var location = response.Headers.Location;
        if (location is null)
        {
            refusal = new Refusal($"HTTP {(int)response.StatusCode} without a Location header", IsFailure: true);
            return null;
        }

        // Location may be relative; resolve it against the URL that returned it.
        var target = location.IsAbsoluteUri ? location : new Uri(current, location);
        if (!UrlNormalizer.TryNormalize(target, out var next))
        {
            refusal = new Refusal($"Redirect to unsupported URL {target}", IsFailure: false);
            return null;
        }

        if (current.Scheme == Uri.UriSchemeHttps && next.Scheme == Uri.UriSchemeHttp)
        {
            var upgraded = new UriBuilder(next) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
            var sameHost = string.Equals(next.Host, current.Host, StringComparison.OrdinalIgnoreCase) && next.IsDefaultPort;
            if (!sameHost || visited.Contains(upgraded.AbsoluteUri))
            {
                refusal = new Refusal($"Refused HTTPS → HTTP redirect to {next}", IsFailure: false);
                return null;
            }

            next = upgraded;
        }

        if (!UrlNormalizer.IsSameSite(next, startingHost))
        {
            refusal = new Refusal($"Redirected off-domain to {next}", IsFailure: false);
            return null;
        }

        if (visited.Contains(next.AbsoluteUri))
        {
            refusal = new Refusal($"Redirect loop: {current} → {next}", IsFailure: true);
            return null;
        }

        return next;
    }

    private static async Task<FetchResult> ReadPageAsync(HttpResponseMessage response, Uri finalUrl, CancellationToken cancellationToken)
    {
        var status = (int)response.StatusCode;
        if (!response.IsSuccessStatusCode)
        {
            return new FetchFailed(finalUrl, status, $"HTTP {status}");
        }

        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (!IsHtml(mediaType))
        {
            return new NonHtmlContent(finalUrl, status, mediaType ?? "unknown");
        }

        var html = await ReadLimitedAsync(response.Content, cancellationToken);
        return new HtmlPage(finalUrl, status, html);
    }

    /// <summary>Media types are case-insensitive (RFC 9110), e.g. "Text/HTML" is HTML.</summary>
    private static bool IsHtml(string? mediaType) =>
        string.Equals(mediaType, "text/html", StringComparison.OrdinalIgnoreCase)
        || string.Equals(mediaType, "application/xhtml+xml", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads at most <see cref="MaxHtmlBytes"/> so a huge page cannot exhaust worker memory.</summary>
    private static async Task<string> ReadLimitedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[MaxHtmlBytes];
        var total = 0;
        int read;
        while (total < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken)) > 0)
        {
            total += read;
        }

        return GetEncoding(content.Headers.ContentType).GetString(buffer, 0, total);
    }

    private static Encoding GetEncoding(MediaTypeHeaderValue? contentType)
    {
        try
        {
            return contentType?.CharSet is { Length: > 0 } charset ? Encoding.GetEncoding(charset.Trim('"')) : Encoding.UTF8;
        }
        catch (ArgumentException)
        {
            return Encoding.UTF8;
        }
    }
}

public static class PageFetcherRegistration
{
    /// <summary>
    /// HTTP client for crawling: 10 s per attempt, up to 2 retries with exponential backoff on transient failures
    /// (network errors, 408, 429, 5xx), 30 s per request until headers arrive. The whole page (redirect hops + body)
    /// is bounded by <see cref="HttpPageFetcher.PageTimeout"/>. No circuit breaker: one shared breaker would let a
    /// single broken site stop crawling for every job.
    /// </summary>
    public static IServiceCollection AddPageFetcher(this IServiceCollection services)
    {
        services.AddHttpClient<IPageFetcher, HttpPageFetcher>(client =>
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("AltevaCrawler/1.0");
                client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml;q=0.9,*/*;q=0.1");
                client.Timeout = Timeout.InfiniteTimeSpan; // the resilience pipeline owns timeouts
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false, // HttpPageFetcher follows redirects itself to apply the crawl policy
                AutomaticDecompression = DecompressionMethods.All,
            })
            .AddResilienceHandler("crawl", pipeline =>
            {
                pipeline.AddTimeout(TimeSpan.FromSeconds(30));
                pipeline.AddRetry(new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = 2,
                    BackoffType = DelayBackoffType.Exponential,
                    Delay = TimeSpan.FromMilliseconds(500),
                    UseJitter = true,
                });
                pipeline.AddTimeout(TimeSpan.FromSeconds(10));
            });

        return services;
    }
}

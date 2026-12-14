using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using Polly.Timeout;

namespace Crawler.Infrastructure.Crawling;

public abstract record FetchResult(Uri FinalUrl);

public sealed record HtmlPage(Uri FinalUrl, int StatusCode, string Html) : FetchResult(FinalUrl);

public sealed record NonHtmlContent(Uri FinalUrl, int StatusCode, string ContentType) : FetchResult(FinalUrl);

public sealed record FetchFailed(Uri FinalUrl, int? StatusCode, string Reason) : FetchResult(FinalUrl);

public interface IPageFetcher
{
    /// <summary>Downloads a page. Never throws for HTTP or network errors; they come back as <see cref="FetchFailed"/>.</summary>
    Task<FetchResult> FetchAsync(Uri url, CancellationToken cancellationToken);
}

public sealed class HttpPageFetcher(HttpClient http) : IPageFetcher
{
    private const int MaxHtmlBytes = 2 * 1024 * 1024;

    public async Task<FetchResult> FetchAsync(Uri url, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var finalUrl = response.RequestMessage?.RequestUri ?? url;
            var status = (int)response.StatusCode;

            if (!response.IsSuccessStatusCode)
            {
                return new FetchFailed(finalUrl, status, DescribeFailure(response.StatusCode));
            }

            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (mediaType is not ("text/html" or "application/xhtml+xml"))
            {
                return new NonHtmlContent(finalUrl, status, mediaType ?? "unknown");
            }

            var html = await ReadLimitedAsync(response.Content, cancellationToken);
            return new HtmlPage(finalUrl, status, html);
        }
        catch (HttpRequestException ex)
        {
            return new FetchFailed(url, (int?)ex.StatusCode, $"Request failed: {ex.Message}");
        }
        catch (Exception ex) when (ex is TimeoutRejectedException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return new FetchFailed(url, null, "Timed out");
        }
    }

    private static string DescribeFailure(HttpStatusCode status) => (int)status is >= 300 and < 400
        ? $"HTTP {(int)status}: redirect was not followed (e.g. HTTPS to HTTP)"
        : $"HTTP {(int)status}";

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
    /// (network errors, 408, 429, 5xx), 30 s overall. No circuit breaker: one shared breaker would let a single
    /// broken site stop crawling for every job.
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
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 5,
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

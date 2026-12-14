using Crawler.Domain.Links;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace Crawler.Api.Jobs;

public static class JobEndpoints
{
    private const int MaxUrlLength = 2048;
    private const int MaxPageSize = 100;

    public static IEndpointRouteBuilder MapJobEndpoints(this IEndpointRouteBuilder app)
    {
        var jobs = app.MapGroup("/api/jobs").WithTags("Jobs");

        jobs.MapPost("/", CreateJob)
            .WithSummary("Create a crawl job")
            .WithDescription("Queues a crawl of the URL. maxDepth is optional (default 2, max 5). Returns the jobId; poll GET /api/jobs/{jobId} for progress.");
        jobs.MapGet("/", GetHistory)
            .WithSummary("List previous jobs")
            .WithDescription("Newest first. page starts at 1; pageSize 1–100 (default 20).");
        jobs.MapGet("/{jobId:guid}", GetJob)
            .WithName("GetJob")
            .WithSummary("Get job status and progress")
            .WithDescription("Status, timestamps, failure reason and page counts by status.");
        jobs.MapGet("/{jobId:guid}/tree", GetTree)
            .WithSummary("Get the discovered page tree")
            .WithDescription("Nested parent → child tree with link counts and Domain Link Ratio per page.");
        jobs.MapGet("/{jobId:guid}/pages/{pageId:guid}/links", GetPageLinks)
            .WithSummary("Get the outgoing links of one page");
        jobs.MapPost("/{jobId:guid}/cancel", CancelJob)
            .WithSummary("Cancel a job")
            .WithDescription("204 when canceled, 409 when the job has already finished.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<Results<AcceptedAtRoute<CreateJobResponse>, ValidationProblem>> CreateJob(
        CreateJobRequest request, JobCommands commands, IOptions<CrawlOptions> options, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Url))
        {
            errors["url"] = ["URL is required."];
        }
        else if (request.Url.Length > MaxUrlLength)
        {
            errors["url"] = [$"URL must be at most {MaxUrlLength} characters."];
        }
        else if (!UrlNormalizer.TryNormalizeAbsolute(request.Url, out _))
        {
            errors["url"] = ["Enter a web address such as example.com or https://example.com (http and https only)."];
        }

        var maxAllowedDepth = options.Value.MaxAllowedDepth;
        if (request.MaxDepth is { } depth && (depth < 0 || depth > maxAllowedDepth))
        {
            errors["maxDepth"] = [$"Max depth must be between 0 and {maxAllowedDepth}."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        UrlNormalizer.TryNormalizeAbsolute(request.Url, out var url);
        var jobId = await commands.CreateAsync(url, request.MaxDepth, cancellationToken);
        return TypedResults.AcceptedAtRoute(new CreateJobResponse(jobId), "GetJob", new { jobId });
    }

    private static async Task<Results<Ok<JobDto>, NotFound>> GetJob(Guid jobId, JobQueries queries, CancellationToken cancellationToken) =>
        await queries.GetJobAsync(jobId, cancellationToken) is { } job ? TypedResults.Ok(job) : TypedResults.NotFound();

    private static async Task<Results<Ok<PageNodeDto>, NotFound>> GetTree(Guid jobId, JobQueries queries, CancellationToken cancellationToken) =>
        await queries.GetTreeAsync(jobId, cancellationToken) is { } tree ? TypedResults.Ok(tree) : TypedResults.NotFound();

    private static async Task<Results<Ok<IReadOnlyList<PageLinkDto>>, NotFound>> GetPageLinks(
        Guid jobId, Guid pageId, JobQueries queries, CancellationToken cancellationToken) =>
        await queries.GetPageLinksAsync(jobId, pageId, cancellationToken) is { } links ? TypedResults.Ok(links) : TypedResults.NotFound();

    private static async Task<Results<Ok<PagedResult<JobSummaryDto>>, ValidationProblem>> GetHistory(
        JobQueries queries, CancellationToken cancellationToken, int page = 1, int pageSize = 20)
    {
        if (page < 1 || pageSize < 1 || pageSize > MaxPageSize)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["page"] = [$"page must be at least 1 and pageSize between 1 and {MaxPageSize}."],
            });
        }

        return TypedResults.Ok(await queries.GetHistoryAsync(page, pageSize, cancellationToken));
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> CancelJob(
        Guid jobId, JobCommands commands, CancellationToken cancellationToken) =>
        await commands.CancelAsync(jobId, cancellationToken) switch
        {
            CancelJobResult.Canceled => TypedResults.NoContent(),
            CancelJobResult.NotFound => TypedResults.NotFound(),
            _ => TypedResults.Problem("The job has already finished.", statusCode: StatusCodes.Status409Conflict),
        };
}

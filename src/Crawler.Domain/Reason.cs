namespace Crawler.Domain;

public static class Reason
{
    /// <summary>Length of the error / failure_reason columns.</summary>
    public const int MaxLength = 1024;

    /// <summary>Keeps reasons (often exception messages) within the column size.</summary>
    public static string? Truncate(string? reason) =>
        reason is { Length: > MaxLength } ? reason[..(MaxLength - 1)] + "…" : reason;
}

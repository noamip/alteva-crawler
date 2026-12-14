using MassTransit;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Crawler.Worker.Crawling;

/// <summary>Message retry for transient infrastructure failures only; everything else fails fast.</summary>
public static class TransientRetryPolicy
{
    public static void Configure(IRetryConfigurator retry)
    {
        retry.Exponential(5, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(1));
        retry.Handle<NpgsqlException>(ex => ex.IsTransient);
        retry.Handle<DbUpdateException>(IsTransientOrDuplicate);
        retry.Handle<TimeoutException>();
    }

    /// <summary>
    /// A unique-key violation means another delivery won a race; on retry the handler sees the page is no longer
    /// queued and does nothing.
    /// </summary>
    private static bool IsTransientOrDuplicate(DbUpdateException ex) => ex.InnerException switch
    {
        PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } => true,
        NpgsqlException npgsql => npgsql.IsTransient,
        _ => false,
    };
}

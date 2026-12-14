using Crawler.Domain.Jobs;
using Crawler.Domain.Pages;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Crawler.Infrastructure.Persistence;

public sealed class CrawlerDbContext(DbContextOptions<CrawlerDbContext> options) : DbContext(options)
{
    public DbSet<CrawlJob> Jobs => Set<CrawlJob>();
    public DbSet<CrawlPage> Pages => Set<CrawlPage>();
    public DbSet<PageLink> PageLinks => Set<PageLink>();

    /// <summary>Locks the job row until the current transaction ends, serializing page updates within one job.</summary>
    public Task<CrawlJob?> LockJobAsync(Guid jobId, CancellationToken cancellationToken) =>
        Jobs.FromSql($"SELECT * FROM crawl_jobs WHERE id = {jobId} FOR UPDATE").SingleOrDefaultAsync(cancellationToken);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CrawlerDbContext).Assembly);

        // MassTransit transactional outbox + inbox tables.
        modelBuilder.AddInboxStateEntity();
        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();
    }
}

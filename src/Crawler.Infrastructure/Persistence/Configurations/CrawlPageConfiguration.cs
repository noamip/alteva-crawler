using Crawler.Domain;
using Crawler.Domain.Jobs;
using Crawler.Domain.Pages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Crawler.Infrastructure.Persistence.Configurations;

internal sealed class CrawlPageConfiguration : IEntityTypeConfiguration<CrawlPage>
{
    public void Configure(EntityTypeBuilder<CrawlPage> builder)
    {
        builder.ToTable("crawl_pages");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.UrlHash).HasMaxLength(32).IsFixedLength();
        builder.Property(p => p.FinalUrlHash).HasMaxLength(32).IsFixedLength();
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.Error).HasMaxLength(Reason.MaxLength);
        builder.Ignore(p => p.IsRoot);

        builder.HasOne<CrawlJob>().WithMany().HasForeignKey(p => p.JobId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<CrawlPage>().WithMany().HasForeignKey(p => p.ParentPageId).OnDelete(DeleteBehavior.Restrict);

        // A normalized URL is crawled at most once per job (idempotency + de-duplication).
        builder.HasIndex(p => new { p.JobId, p.UrlHash }).IsUnique();

        // Progress counts and the "anything still queued?" completion check.
        builder.HasIndex(p => new { p.JobId, p.Status });
        builder.HasIndex(p => p.ParentPageId);

        // "Was this URL already crawled, possibly as the target of another page's redirect?"
        builder.HasIndex(p => new { p.JobId, p.FinalUrlHash });
    }
}

using Crawler.Domain;
using Crawler.Domain.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Crawler.Infrastructure.Persistence.Configurations;

internal sealed class CrawlJobConfiguration : IEntityTypeConfiguration<CrawlJob>
{
    public void Configure(EntityTypeBuilder<CrawlJob> builder)
    {
        builder.ToTable("crawl_jobs");
        builder.HasKey(j => j.Id);
        builder.Property(j => j.Url).HasMaxLength(2048);
        builder.Property(j => j.StartingHost).HasMaxLength(255);
        builder.Property(j => j.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(j => j.FailureReason).HasMaxLength(Reason.MaxLength);
        builder.Ignore(j => j.IsTerminal);

        // History: newest first, paginated.
        builder.HasIndex(j => j.CreatedAt).IsDescending();
    }
}

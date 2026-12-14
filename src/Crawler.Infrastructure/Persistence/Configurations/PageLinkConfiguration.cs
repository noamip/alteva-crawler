using Crawler.Domain.Pages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Crawler.Infrastructure.Persistence.Configurations;

internal sealed class PageLinkConfiguration : IEntityTypeConfiguration<PageLink>
{
    public void Configure(EntityTypeBuilder<PageLink> builder)
    {
        builder.ToTable("page_links");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.UrlHash).HasMaxLength(32).IsFixedLength();
        builder.HasOne<CrawlPage>().WithMany().HasForeignKey(l => l.PageId).OnDelete(DeleteBehavior.Cascade);

        // Same link is stored once per page, even if the page is processed twice.
        builder.HasIndex(l => new { l.PageId, l.UrlHash }).IsUnique();
    }
}

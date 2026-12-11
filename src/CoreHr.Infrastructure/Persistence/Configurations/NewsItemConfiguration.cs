using CoreHr.Domain.Companies;
using CoreHr.Domain.News;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreHr.Infrastructure.Persistence.Configurations;

internal sealed class NewsItemConfiguration : IEntityTypeConfiguration<NewsItem>
{
    public void Configure(EntityTypeBuilder<NewsItem> builder)
    {
        // The unique pair is what lets the image point at its news and its company together.
        builder.ToTable("news_items");
        builder.HasKey(news => news.Id);
        builder.HasAlternateKey(news => new { news.TenantId, news.Id });

        builder.Property(news => news.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(news => news.TenantId).HasColumnName("tenant_id");
        builder.Property(news => news.Title).HasColumnName("title");
        builder.Property(news => news.Body).HasColumnName("body");
        builder.Property(news => news.CreatedAt).HasColumnName("created_at");
        builder.Property(news => news.UpdatedAt).HasColumnName("updated_at");
        builder.Property(news => news.Version).HasColumnName("version");

        // The list is read newest first, a page at a time.
        builder.HasIndex(news => new { news.TenantId, news.CreatedAt, news.Id });

        builder.HasOne<Company>()
            .WithMany()
            .HasForeignKey(news => news.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

using CoreHr.Domain.News;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreHr.Infrastructure.Persistence.Configurations;

internal sealed class NewsImageConfiguration : IEntityTypeConfiguration<NewsImage>
{
    public void Configure(EntityTypeBuilder<NewsImage> builder)
    {
        builder.ToTable(
            "news_images",
            table =>
            {
                // The same limits the domain checks, so an image that got past it still cannot be kept.
                table.HasCheckConstraint("ck_news_images_type", "content_type IN ('image/png', 'image/jpeg')");
                table.HasCheckConstraint("ck_news_images_size", $"octet_length(data) BETWEEN 1 AND {NewsImage.MaxBytes}");
            });

        // One image per news: the news is the key.
        builder.HasKey(image => image.NewsId);

        builder.Property(image => image.NewsId).HasColumnName("news_id").ValueGeneratedNever();
        builder.Property(image => image.TenantId).HasColumnName("tenant_id");
        builder.Property(image => image.ContentType).HasColumnName("content_type");
        builder.Property(image => image.Data).HasColumnName("data").HasColumnType("bytea");
        builder.Property(image => image.UpdatedAt).HasColumnName("updated_at");

        // Deleting the news takes its image with it.
        builder.HasOne<NewsItem>()
            .WithMany()
            .HasForeignKey(image => new { image.TenantId, image.NewsId })
            .HasPrincipalKey(news => new { news.TenantId, news.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

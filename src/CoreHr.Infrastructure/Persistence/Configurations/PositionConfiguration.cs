using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreHr.Infrastructure.Persistence.Configurations;

internal sealed class PositionConfiguration : IEntityTypeConfiguration<Position>
{
    public void Configure(EntityTypeBuilder<Position> builder)
    {
        builder.ToTable("positions");
        builder.HasKey(position => position.Id);

        builder.Property(position => position.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(position => position.TenantId).HasColumnName("tenant_id");
        builder.Property(position => position.Name).HasColumnName("name");
        builder.Property(position => position.CreatedAt).HasColumnName("created_at");

        builder.HasOne<Company>()
            .WithMany()
            .HasForeignKey(position => position.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

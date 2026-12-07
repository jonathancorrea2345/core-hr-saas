using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreHr.Infrastructure.Persistence.Configurations;

internal sealed class IdentityDocumentTypeConfiguration : IEntityTypeConfiguration<IdentityDocumentType>
{
    public void Configure(EntityTypeBuilder<IdentityDocumentType> builder)
    {
        builder.ToTable("identity_document_types");
        builder.HasKey(type => type.Id);

        builder.Property(type => type.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(type => type.TenantId).HasColumnName("tenant_id");
        builder.Property(type => type.Name).HasColumnName("name");
        builder.Property(type => type.CreatedAt).HasColumnName("created_at");

        builder.HasOne<Company>()
            .WithMany()
            .HasForeignKey(type => type.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

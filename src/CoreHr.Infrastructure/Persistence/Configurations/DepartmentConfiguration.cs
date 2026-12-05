using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreHr.Infrastructure.Persistence.Configurations;

internal sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.ToTable("departments");
        builder.HasKey(department => department.Id);

        builder.Property(department => department.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(department => department.TenantId).HasColumnName("tenant_id");
        builder.Property(department => department.Name).HasColumnName("name");
        builder.Property(department => department.ParentId).HasColumnName("parent_id");
        builder.Property(department => department.CreatedAt).HasColumnName("created_at");

        builder.HasOne<Company>()
            .WithMany()
            .HasForeignKey(department => department.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        // The parent key includes the tenant, so the database rejects a parent from another tenant.
        builder.HasOne<Department>()
            .WithMany()
            .HasForeignKey(department => new { department.TenantId, department.ParentId })
            .HasPrincipalKey(department => new { department.TenantId, department.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

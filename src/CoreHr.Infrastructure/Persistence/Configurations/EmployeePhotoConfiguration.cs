using CoreHr.Domain.Employees;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreHr.Infrastructure.Persistence.Configurations;

internal sealed class EmployeePhotoConfiguration : IEntityTypeConfiguration<EmployeePhoto>
{
    public void Configure(EntityTypeBuilder<EmployeePhoto> builder)
    {
        builder.ToTable(
            "employee_photos",
            table =>
            {
                // The same limits the domain checks, so a photo that got past it still cannot be kept.
                table.HasCheckConstraint("ck_employee_photos_type", "content_type IN ('image/png', 'image/jpeg')");
                table.HasCheckConstraint("ck_employee_photos_size", $"octet_length(data) BETWEEN 1 AND {EmployeePhoto.MaxBytes}");
            });

        // One photo per employee: the employee is the key.
        builder.HasKey(photo => photo.EmployeeId);

        builder.Property(photo => photo.EmployeeId).HasColumnName("employee_id").ValueGeneratedNever();
        builder.Property(photo => photo.TenantId).HasColumnName("tenant_id");
        builder.Property(photo => photo.ContentType).HasColumnName("content_type");
        builder.Property(photo => photo.Data).HasColumnName("data").HasColumnType("bytea");
        builder.Property(photo => photo.UpdatedAt).HasColumnName("updated_at");

        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(photo => new { photo.TenantId, photo.EmployeeId })
            .HasPrincipalKey(employee => new { employee.TenantId, employee.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

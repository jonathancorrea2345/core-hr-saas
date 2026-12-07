using CoreHr.Domain.Employees;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreHr.Infrastructure.Persistence.Configurations;

internal sealed class EmployeeAssignmentConfiguration : IEntityTypeConfiguration<EmployeeAssignment>
{
    public void Configure(EntityTypeBuilder<EmployeeAssignment> builder)
    {
        builder.ToTable(
            "employee_assignments",
            table => table.HasCheckConstraint("ck_employee_assignments_manager_not_self", "manager_id <> employee_id"));
        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entry => entry.TenantId).HasColumnName("tenant_id");
        builder.Property(entry => entry.EmployeeId).HasColumnName("employee_id");
        builder.Property(entry => entry.EffectiveFrom).HasColumnName("effective_from");
        builder.Property(entry => entry.PositionId).HasColumnName("position_id");
        builder.Property(entry => entry.PositionName).HasColumnName("position_name");
        builder.Property(entry => entry.DepartmentId).HasColumnName("department_id");
        builder.Property(entry => entry.DepartmentPath).HasColumnName("department_path");
        builder.Property(entry => entry.ManagerId).HasColumnName("manager_id");

        builder.HasIndex(entry => new { entry.TenantId, entry.EmployeeId, entry.EffectiveFrom })
            .IsUnique()
            .HasDatabaseName("ix_employee_assignments_day");

        // No key to positions or departments: the history keeps their names and must not stop them being deleted.
        // The people it names are employees of the same company, and those are never removed.
        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(entry => new { entry.TenantId, entry.EmployeeId })
            .HasPrincipalKey(employee => new { employee.TenantId, employee.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(entry => new { entry.TenantId, entry.ManagerId })
            .HasPrincipalKey(manager => new { manager.TenantId, manager.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

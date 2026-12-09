using CoreHr.Domain.Employees;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreHr.Infrastructure.Persistence.Configurations;

internal sealed class EmployeeTerminationConfiguration : IEntityTypeConfiguration<EmployeeTermination>
{
    public void Configure(EntityTypeBuilder<EmployeeTermination> builder)
    {
        builder.ToTable("employee_terminations");
        builder.HasKey(termination => termination.Id);

        builder.Property(termination => termination.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(termination => termination.TenantId).HasColumnName("tenant_id");
        builder.Property(termination => termination.EmployeeId).HasColumnName("employee_id");
        builder.Property(termination => termination.TerminatedOn).HasColumnName("terminated_on");
        builder.Property(termination => termination.Reason).HasColumnName("reason").HasConversion<string>();
        builder.Property(termination => termination.RehiredOn).HasColumnName("rehired_on");

        // Only one termination can be open: the employee is either gone or back.
        builder.HasIndex(termination => new { termination.TenantId, termination.EmployeeId })
            .IsUnique()
            .HasFilter("rehired_on IS NULL")
            .HasDatabaseName("ix_employee_terminations_open");

        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(termination => new { termination.TenantId, termination.EmployeeId })
            .HasPrincipalKey(employee => new { employee.TenantId, employee.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

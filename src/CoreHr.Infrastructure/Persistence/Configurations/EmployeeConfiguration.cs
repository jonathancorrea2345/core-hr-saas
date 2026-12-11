using CoreHr.Domain.Companies;
using CoreHr.Domain.Employees;
using CoreHr.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreHr.Infrastructure.Persistence.Configurations;

internal sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.ToTable("employees", table =>
        {
            table.HasCheckConstraint("ck_employees_manager_not_self", "manager_id <> id");
            table.HasCheckConstraint(
                "ck_employees_active_has_assignment",
                "terminated_on IS NOT NULL OR (position_id IS NOT NULL AND department_id IS NOT NULL)");
        });
        builder.HasKey(employee => employee.Id);

        builder.Property(employee => employee.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(employee => employee.TenantId).HasColumnName("tenant_id");
        builder.Property(employee => employee.FirstName).HasColumnName("first_name");
        builder.Property(employee => employee.LastName).HasColumnName("last_name");
        builder.Property(employee => employee.SearchName).HasColumnName("search_name");
        builder.Property(employee => employee.DocumentTypeId).HasColumnName("document_type_id");
        builder.Property(employee => employee.DocumentNumber).HasColumnName("document_number");
        builder.Property(employee => employee.WorkEmail).HasColumnName("work_email");
        builder.Property(employee => employee.HireDate).HasColumnName("hire_date");
        builder.Property(employee => employee.PositionId).HasColumnName("position_id");
        builder.Property(employee => employee.DepartmentId).HasColumnName("department_id");
        builder.Property(employee => employee.Phone).HasColumnName("phone");
        builder.Property(employee => employee.PersonalEmail).HasColumnName("personal_email");
        builder.Property(employee => employee.Address).HasColumnName("address");
        builder.Property(employee => employee.ManagerId).HasColumnName("manager_id");
        builder.Property(employee => employee.TerminatedOn).HasColumnName("terminated_on");
        builder.Property(employee => employee.AnonymizedAt).HasColumnName("anonymized_at");
        builder.Property(employee => employee.CreatedAt).HasColumnName("created_at");
        builder.Property(employee => employee.Version).HasColumnName("version");

        builder.HasOne<Company>()
            .WithMany()
            .HasForeignKey(employee => employee.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        // Each key includes the tenant, so the database rejects data of another company, and Restrict keeps what an
        // employee uses from being deleted, even by a request running at the same moment.
        builder.HasOne<Department>()
            .WithMany()
            .HasForeignKey(employee => new { employee.TenantId, employee.DepartmentId })
            .HasPrincipalKey(department => new { department.TenantId, department.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Position>()
            .WithMany()
            .HasForeignKey(employee => new { employee.TenantId, employee.PositionId })
            .HasPrincipalKey(position => new { position.TenantId, position.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(employee => new { employee.TenantId, employee.ManagerId })
            .HasPrincipalKey(manager => new { manager.TenantId, manager.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<IdentityDocumentType>()
            .WithMany()
            .HasForeignKey(employee => new { employee.TenantId, employee.DocumentTypeId })
            .HasPrincipalKey(type => new { type.TenantId, type.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

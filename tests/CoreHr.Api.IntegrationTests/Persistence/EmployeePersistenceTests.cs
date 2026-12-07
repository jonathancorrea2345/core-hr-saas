using CoreHr.Domain.Companies;
using CoreHr.Domain.Employees;
using CoreHr.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

/// <summary>
/// The database keeps employees apart per company, unique within it, tied only to their own company's data, and the
/// application cannot delete them.
/// </summary>
public class EmployeePersistenceTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_employee_is_stored_and_read_back()
    {
        var seed = await CompanyWithEmployeeAsync();
        await using var context = database.CreateAppContext(seed.CompanyId);

        var stored = await context.Employees.SingleAsync();

        Assert.Equal(("Ana", "Restrepo", "AB-123", "ana@andina.example"),
            (stored.FirstName, stored.LastName, stored.DocumentNumber, stored.WorkEmail));
        Assert.Equal(new DateOnly(2026, 3, 1), stored.HireDate);
        Assert.Equal((null, null, null), (stored.Phone, stored.PersonalEmail, stored.Address));
    }

    [Fact]
    public async Task A_company_cannot_repeat_a_document_even_with_other_letter_case()
    {
        var seed = await CompanyWithEmployeeAsync();

        var violation = await RejectedAsync(seed, seed.Details with { DocumentNumber = "ab-123", WorkEmail = "other@andina.example" });

        Assert.Equal("ix_employees_document", violation.ConstraintName);
    }

    [Fact]
    public async Task A_company_cannot_repeat_a_work_email_even_with_other_letter_case()
    {
        var seed = await CompanyWithEmployeeAsync();

        var violation = await RejectedAsync(seed, seed.Details with { DocumentNumber = "CD-9", WorkEmail = "ANA@andina.example" });

        Assert.Equal("ix_employees_work_email", violation.ConstraintName);
    }

    [Fact]
    public async Task Another_company_may_use_the_same_document_and_work_email()
    {
        await CompanyWithEmployeeAsync();

        // The helper creates the same document and email again, in a new company.
        await CompanyWithEmployeeAsync();
    }

    [Fact]
    public async Task An_employee_cannot_point_to_another_company_data()
    {
        var seed = await CompanyWithEmployeeAsync();
        var other = await CompanyWithEmployeeAsync();
        var fresh = seed.Details with { DocumentNumber = "CD-9", WorkEmail = "other@andina.example" };

        foreach (var details in new[]
        {
            fresh with { DepartmentId = other.Details.DepartmentId },
            fresh with { PositionId = other.Details.PositionId },
            fresh with { DocumentTypeId = other.Details.DocumentTypeId },
        })
        {
            var violation = await RejectedAsync(seed, details);

            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, violation.SqlState);
        }
    }

    [Fact]
    public async Task A_manager_is_another_employee_of_the_same_company()
    {
        var seed = await CompanyWithEmployeeAsync();
        var other = await CompanyWithEmployeeAsync();
        await using var context = database.CreateAppContext(seed.CompanyId);
        var id = (await context.Employees.SingleAsync()).Id;
        await using var foreignContext = database.CreateAppContext(other.CompanyId);
        var foreignId = (await foreignContext.Employees.SingleAsync()).Id;

        var foreign = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlAsync(
            $"UPDATE employees SET manager_id = {foreignId} WHERE id = {id}"));
        var self = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlAsync(
            $"UPDATE employees SET manager_id = {id} WHERE id = {id}"));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, foreign.SqlState);
        Assert.Equal("ck_employees_manager_not_self", self.ConstraintName);
    }

    [Theory]
    [InlineData("departments")]
    [InlineData("positions")]
    [InlineData("identity_document_types")]
    public async Task What_an_employee_uses_cannot_be_deleted(string table)
    {
        var seed = await CompanyWithEmployeeAsync();
        await using var context = database.CreateAppContext(seed.CompanyId);

#pragma warning disable EF1002 // The table name comes from the test data above.
        var violation = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.ExecuteSqlRawAsync($"DELETE FROM {table}"));
#pragma warning restore EF1002

        // PostgreSQL reports ON DELETE RESTRICT with its own code, not the one of a foreign key violation.
        Assert.Equal(PostgresErrorCodes.RestrictViolation, violation.SqlState);
    }

    [Fact]
    public async Task The_application_cannot_delete_an_employee()
    {
        var seed = await CompanyWithEmployeeAsync();
        await using var context = database.CreateAppContext(seed.CompanyId);

        var violation = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.ExecuteSqlAsync($"DELETE FROM employees"));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, violation.SqlState);
    }

    [Fact]
    public async Task The_application_role_can_only_read_add_and_change()
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT string_agg(privilege_type, ',' ORDER BY privilege_type) FROM information_schema.role_table_grants "
            + "WHERE table_name = 'employees' AND grantee = 'corehr_app'",
            connection);

        Assert.Equal("INSERT,SELECT,UPDATE", await command.ExecuteScalarAsync() as string);
    }

    [Fact]
    public async Task The_query_filter_isolates_without_row_level_security()
    {
        var seed = await CompanyWithEmployeeAsync();
        await CompanyWithEmployeeAsync();

        // The administrator bypasses Row-Level Security, so only the query filter applies here.
        await using var context = DatabaseFixture.CreateContext(database.AdminConnectionString, seed.CompanyId);

        Assert.Equal([seed.EmployeeId], await context.Employees.Select(employee => employee.Id).ToListAsync());
    }

    [Fact]
    public async Task Row_level_security_hides_and_protects_another_company_employees()
    {
        var seed = await CompanyWithEmployeeAsync();
        var other = await CompanyWithEmployeeAsync();
        await using var context = database.CreateAppContext(seed.CompanyId);

        var ids = await context.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM employees").ToListAsync();
        var updated = await context.Database.ExecuteSqlAsync(
            $"UPDATE employees SET last_name = 'Stolen' WHERE id = {other.EmployeeId}");
        context.Add(Employee.Create(other.CompanyId, other.Details with { DocumentNumber = "X-1", WorkEmail = "x@x.example" }, Now));
        var inserted = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Equal([seed.EmployeeId], ids);
        Assert.Equal(0, updated);
        Assert.Equal(
            PostgresErrorCodes.InsufficientPrivilege,
            Assert.IsType<PostgresException>(inserted.InnerException).SqlState);
    }

    private async Task<PostgresException> RejectedAsync(Seed seed, EmployeeDetails details)
    {
        await using var context = database.CreateAppContext(seed.CompanyId);
        context.Add(Employee.Create(seed.CompanyId, details, Now));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        return Assert.IsType<PostgresException>(exception.InnerException);
    }

    private async Task<Seed> CompanyWithEmployeeAsync()
    {
        var company = Company.Create($"employees-{Guid.NewGuid():N}", "Company", "UTC", "en", Now);
        var department = Department.Create(company.Id, "Sales", Now);
        var position = Position.Create(company.Id, "Analyst", Now);
        var type = IdentityDocumentType.Create(company.Id, "Passport", Now);
        var details = new EmployeeDetails(
            "Ana", "Restrepo", type.Id, "AB-123", "ana@andina.example", new DateOnly(2026, 3, 1), position.Id, department.Id);
        var employee = Employee.Create(company.Id, details, Now);

        await using var context = database.CreateAppContext(company.Id);
        context.AddRange(company, department, position, type, employee);
        await context.SaveChangesAsync();

        return new Seed(company.Id, employee.Id, details);
    }

    private sealed record Seed(Guid CompanyId, Guid EmployeeId, EmployeeDetails Details);
}

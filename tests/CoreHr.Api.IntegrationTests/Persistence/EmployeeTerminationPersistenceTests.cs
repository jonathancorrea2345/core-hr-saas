using CoreHr.Domain.Companies;
using CoreHr.Domain.Employees;
using CoreHr.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

/// <summary>
/// The database keeps terminations apart per company, tied only to its own employees, with a single open one per
/// employee, and refuses an active employee without position or department.
/// </summary>
public class EmployeeTerminationPersistenceTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Hired = new(2026, 3, 1);
    private static readonly DateOnly Left = new(2026, 10, 1);

    [Fact]
    public async Task A_termination_is_stored_and_read_back()
    {
        var seed = await CompanyAsync();
        await using var context = database.CreateAppContext(seed.CompanyId);
        context.Add(EmployeeTermination.Open(seed.CompanyId, seed.EmployeeId, Left, TerminationReason.Retirement));
        await context.SaveChangesAsync();

        var stored = await context.EmployeeTerminations.SingleAsync();

        Assert.Equal((seed.EmployeeId, Left, TerminationReason.Retirement, (DateOnly?)null),
            (stored.EmployeeId, stored.TerminatedOn, stored.Reason, stored.RehiredOn));
    }

    [Fact]
    public async Task An_employee_cannot_have_two_terminations_without_a_rehire()
    {
        var seed = await CompanyAsync();
        await StoreAsync(seed, EmployeeTermination.Open(seed.CompanyId, seed.EmployeeId, Left, TerminationReason.Other));

        var violation = await RejectedAsync(
            seed, EmployeeTermination.Open(seed.CompanyId, seed.EmployeeId, Left.AddDays(5), TerminationReason.Dismissal));

        Assert.Equal("ix_employee_terminations_open", violation.ConstraintName);
    }

    [Fact]
    public async Task A_termination_only_names_an_employee_of_its_company()
    {
        var seed = await CompanyAsync();
        var other = await CompanyAsync();

        var violation = await RejectedAsync(
            seed, EmployeeTermination.Open(seed.CompanyId, other.EmployeeId, Left, TerminationReason.Other));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, violation.SqlState);
    }

    [Fact]
    public async Task An_active_employee_without_position_or_department_is_rejected()
    {
        var seed = await CompanyAsync();
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();

        foreach (var column in new[] { "position_id", "department_id" })
        {
            await using var command = new NpgsqlCommand($"UPDATE employees SET {column} = NULL WHERE id = @id", connection);
            command.Parameters.AddWithValue("id", seed.EmployeeId);

            var violation = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

            Assert.Equal("ck_employees_active_has_assignment", violation.ConstraintName);
        }
    }

    [Fact]
    public async Task An_employee_who_left_is_stored_without_position_department_or_manager()
    {
        var seed = await CompanyAsync();
        await using var context = database.CreateAppContext(seed.CompanyId);
        var employee = await context.Employees.SingleAsync(e => e.Id == seed.EmployeeId);

        employee.Terminate(Left);
        await context.SaveChangesAsync();

        await using var fresh = database.CreateAppContext(seed.CompanyId);
        var stored = await fresh.Employees.SingleAsync(e => e.Id == seed.EmployeeId);
        Assert.Equal((Left, (Guid?)null, (Guid?)null, (Guid?)null),
            (stored.TerminatedOn, stored.PositionId, stored.DepartmentId, stored.ManagerId));
    }

    [Fact]
    public async Task The_application_role_reads_adds_changes_and_deletes()
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT string_agg(privilege_type, ',' ORDER BY privilege_type) FROM information_schema.role_table_grants "
            + "WHERE table_name = 'employee_terminations' AND grantee = 'corehr_app'",
            connection);

        Assert.Equal("DELETE,INSERT,SELECT,UPDATE", await command.ExecuteScalarAsync() as string);
    }

    [Fact]
    public async Task The_query_filter_isolates_without_row_level_security()
    {
        var seed = await CompanyAsync();
        var other = await CompanyAsync();
        await StoreAsync(seed, EmployeeTermination.Open(seed.CompanyId, seed.EmployeeId, Left, TerminationReason.Other));
        await StoreAsync(other, EmployeeTermination.Open(other.CompanyId, other.EmployeeId, Left, TerminationReason.Other));

        // The administrator bypasses Row-Level Security, so only the query filter applies here.
        await using var context = DatabaseFixture.CreateContext(database.AdminConnectionString, seed.CompanyId);

        Assert.Equal([seed.EmployeeId], await context.EmployeeTerminations.Select(t => t.EmployeeId).ToListAsync());
    }

    [Fact]
    public async Task Row_level_security_hides_and_protects_another_company_terminations()
    {
        var seed = await CompanyAsync();
        var other = await CompanyAsync();
        await StoreAsync(seed, EmployeeTermination.Open(seed.CompanyId, seed.EmployeeId, Left, TerminationReason.Other));
        await StoreAsync(other, EmployeeTermination.Open(other.CompanyId, other.EmployeeId, Left, TerminationReason.Other));
        await using var context = database.CreateAppContext(seed.CompanyId);

        var ids = await context.Database
            .SqlQuery<Guid>($"SELECT employee_id AS \"Value\" FROM employee_terminations").ToListAsync();
        var updated = await context.Database.ExecuteSqlAsync(
            $"UPDATE employee_terminations SET reason = 'Stolen' WHERE employee_id = {other.EmployeeId}");
        var deleted = await context.Database.ExecuteSqlAsync(
            $"DELETE FROM employee_terminations WHERE employee_id = {other.EmployeeId}");
        var inserted = await RejectedAsync(
            seed, EmployeeTermination.Open(other.CompanyId, other.EmployeeId, Left.AddDays(3), TerminationReason.Other));

        Assert.Equal([seed.EmployeeId], ids);
        Assert.Equal((0, 0), (updated, deleted));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, inserted.SqlState);
    }

    private async Task StoreAsync(Seed seed, EmployeeTermination termination)
    {
        await using var context = database.CreateAppContext(seed.CompanyId);
        context.Add(termination);
        await context.SaveChangesAsync();
    }

    private async Task<PostgresException> RejectedAsync(Seed seed, EmployeeTermination termination)
    {
        await using var context = database.CreateAppContext(seed.CompanyId);
        context.Add(termination);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        return Assert.IsType<PostgresException>(exception.InnerException);
    }

    // A company with a manager and an employee who reports to them.
    private async Task<Seed> CompanyAsync()
    {
        var company = Company.Create($"terminations-{Guid.NewGuid():N}", "Company", "UTC", "en", Now);
        var department = Department.Create(company.Id, "Sales", Now);
        var position = Position.Create(company.Id, "Analyst", Now);
        var type = IdentityDocumentType.Create(company.Id, "Passport", Now);
        var details = new EmployeeDetails(
            "Bea", "Restrepo", type.Id, "AB-1", "bea@andina.example", Hired, position.Id, department.Id);
        var manager = Employee.Create(company.Id, details, Now);
        var employee = Employee.Create(
            company.Id,
            details with { FirstName = "Ana", DocumentNumber = "AB-2", WorkEmail = "ana@andina.example", ManagerId = manager.Id },
            Now);

        await using var context = database.CreateAppContext(company.Id);
        context.AddRange(company, department, position, type, manager, employee);
        await context.SaveChangesAsync();

        return new Seed(company.Id, employee.Id);
    }

    private sealed record Seed(Guid CompanyId, Guid EmployeeId);
}

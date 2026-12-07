using CoreHr.Domain.Companies;
using CoreHr.Domain.Employees;
using CoreHr.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

/// <summary>
/// The database keeps the history apart per company, tied only to its own employees, with one entry per day, and
/// without holding on to the positions and departments it names.
/// </summary>
public class EmployeeAssignmentPersistenceTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Hired = new(2026, 3, 1);

    [Fact]
    public async Task An_entry_is_stored_and_read_back()
    {
        var seed = await CompanyAsync();
        await using var context = database.CreateAppContext(seed.CompanyId);

        var stored = await context.EmployeeAssignments.SingleAsync();

        Assert.Equal((seed.EmployeeId, Hired, "Analyst", "Sales", seed.ManagerId),
            (stored.EmployeeId, stored.EffectiveFrom, stored.PositionName, stored.DepartmentPath, stored.ManagerId));
        Assert.Equal((seed.Situation.PositionId, seed.Situation.DepartmentId), (stored.PositionId, stored.DepartmentId));
    }

    [Fact]
    public async Task An_employee_has_one_entry_per_day()
    {
        var seed = await CompanyAsync();

        var violation = await RejectedAsync(
            seed, EmployeeAssignment.Initial(seed.CompanyId, seed.EmployeeId, Hired, seed.Situation));

        Assert.Equal("ix_employee_assignments_day", violation.ConstraintName);
    }

    [Fact]
    public async Task An_entry_only_names_employees_of_its_company_and_never_its_own_as_manager()
    {
        var seed = await CompanyAsync();
        var other = await CompanyAsync();
        var day = Hired.AddDays(1);

        var foreignEmployee = await RejectedAsync(
            seed, EmployeeAssignment.Initial(seed.CompanyId, other.EmployeeId, day, seed.Situation));
        var foreignManager = await RejectedAsync(
            seed, EmployeeAssignment.Initial(seed.CompanyId, seed.EmployeeId, day, seed.Situation with { ManagerId = other.ManagerId }));
        var self = await RejectedAsync(
            seed, EmployeeAssignment.Initial(seed.CompanyId, seed.EmployeeId, day, seed.Situation with { ManagerId = seed.EmployeeId }));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, foreignEmployee.SqlState);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, foreignManager.SqlState);
        Assert.Equal("ck_employee_assignments_manager_not_self", self.ConstraintName);
    }

    [Fact]
    public async Task The_history_does_not_keep_a_position_or_department_from_being_deleted()
    {
        var seed = await CompanyAsync();
        var position = Position.Create(seed.CompanyId, "Assistant", Now);
        var department = Department.Create(seed.CompanyId, "Old", Now);
        await using var context = database.CreateAppContext(seed.CompanyId);
        context.AddRange(position, department);
        context.Add(EmployeeAssignment.Initial(
            seed.CompanyId, seed.EmployeeId, Hired.AddDays(1),
            new EmploymentSituation(position.Id, "Assistant", department.Id, "Old", null)));
        await context.SaveChangesAsync();

        context.RemoveRange(position, department);
        await context.SaveChangesAsync();

        Assert.Contains("Assistant", await context.EmployeeAssignments.Select(entry => entry.PositionName).ToListAsync());
    }

    [Fact]
    public async Task The_application_role_reads_adds_changes_and_deletes()
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT string_agg(privilege_type, ',' ORDER BY privilege_type) FROM information_schema.role_table_grants "
            + "WHERE table_name = 'employee_assignments' AND grantee = 'corehr_app'",
            connection);

        Assert.Equal("DELETE,INSERT,SELECT,UPDATE", await command.ExecuteScalarAsync() as string);
    }

    [Fact]
    public async Task The_query_filter_isolates_without_row_level_security()
    {
        var seed = await CompanyAsync();
        await CompanyAsync();

        // The administrator bypasses Row-Level Security, so only the query filter applies here.
        await using var context = DatabaseFixture.CreateContext(database.AdminConnectionString, seed.CompanyId);

        Assert.Equal([seed.EmployeeId], await context.EmployeeAssignments.Select(entry => entry.EmployeeId).ToListAsync());
    }

    [Fact]
    public async Task Row_level_security_hides_and_protects_another_company_history()
    {
        var seed = await CompanyAsync();
        var other = await CompanyAsync();
        await using var context = database.CreateAppContext(seed.CompanyId);

        var ids = await context.Database
            .SqlQuery<Guid>($"SELECT employee_id AS \"Value\" FROM employee_assignments").ToListAsync();
        var updated = await context.Database.ExecuteSqlAsync(
            $"UPDATE employee_assignments SET position_name = 'Stolen' WHERE employee_id = {other.EmployeeId}");
        var deleted = await context.Database.ExecuteSqlAsync(
            $"DELETE FROM employee_assignments WHERE employee_id = {other.EmployeeId}");
        var inserted = await RejectedAsync(
            seed, EmployeeAssignment.Initial(other.CompanyId, other.EmployeeId, Hired.AddDays(1), other.Situation));

        Assert.Equal([seed.EmployeeId], ids);
        Assert.Equal((0, 0), (updated, deleted));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, inserted.SqlState);
    }

    private async Task<PostgresException> RejectedAsync(Seed seed, EmployeeAssignment entry)
    {
        await using var context = database.CreateAppContext(seed.CompanyId);
        context.Add(entry);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        return Assert.IsType<PostgresException>(exception.InnerException);
    }

    // A company with a manager and an employee who reports to them, with the initial entry of the latter.
    private async Task<Seed> CompanyAsync()
    {
        var company = Company.Create($"history-{Guid.NewGuid():N}", "Company", "UTC", "en", Now);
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
        var situation = new EmploymentSituation(position.Id, "Analyst", department.Id, "Sales", manager.Id);

        await using var context = database.CreateAppContext(company.Id);
        context.AddRange(company, department, position, type, manager, employee);
        context.Add(EmployeeAssignment.Initial(company.Id, employee.Id, Hired, situation));
        await context.SaveChangesAsync();

        return new Seed(company.Id, employee.Id, manager.Id, situation);
    }

    private sealed record Seed(Guid CompanyId, Guid EmployeeId, Guid ManagerId, EmploymentSituation Situation);
}

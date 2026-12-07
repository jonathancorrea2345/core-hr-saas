using CoreHr.Domain.Companies;
using CoreHr.Domain.Employees;
using CoreHr.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

/// <summary>Employees registered before the history existed receive their initial entry with the migration.</summary>
public class EmploymentHistoryBackfillTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Migrating_gives_each_existing_employee_an_entry_from_the_hire_date()
    {
        // Migrations run as the schema owner, which is how they run in Compose.
        var migrator = new NpgsqlConnectionStringBuilder(database.AppConnectionString) { Username = "corehr_migrator" };
        await using var schema = DatabaseFixture.CreateContext(migrator.ConnectionString);
        await schema.GetService<IMigrator>().MigrateAsync("EmployeeManager");

        var first = await RegisterAsync();
        var second = await RegisterAsync();

        await schema.Database.MigrateAsync();

        foreach (var company in new[] { first, second })
        {
            await using var context = database.CreateAppContext(company.Id);
            var entries = await context.EmployeeAssignments.OrderBy(entry => entry.EffectiveFrom).ToListAsync();

            Assert.Equal(
                [
                    (company.Manager.Id, new DateOnly(2025, 1, 10), "Director", "Operations", null),
                    (company.Employee.Id, new DateOnly(2026, 3, 1), "Analyst", "Operations / Warehouse / Night", company.Manager.Id),
                ],
                entries.Select(entry =>
                    (entry.EmployeeId, entry.EffectiveFrom, entry.PositionName, entry.DepartmentPath, entry.ManagerId)));
            Assert.Equal(
                (company.Employee.PositionId, company.Employee.DepartmentId),
                (entries[1].PositionId, entries[1].DepartmentId));
        }
    }

    private async Task<(Guid Id, Employee Manager, Employee Employee)> RegisterAsync()
    {
        var company = Company.Create($"history-backfill-{Guid.NewGuid():N}", "Company", "UTC", "en", Now);
        var operations = Department.Create(company.Id, "Operations", Now);
        var warehouse = Department.Create(company.Id, "Warehouse", Now, operations);
        var night = Department.Create(company.Id, "Night", Now, warehouse);
        var director = Position.Create(company.Id, "Director", Now);
        var analyst = Position.Create(company.Id, "Analyst", Now);
        var type = IdentityDocumentType.Create(company.Id, "Passport", Now);
        var manager = Employee.Create(
            company.Id,
            new EmployeeDetails(
                "Bea", "Restrepo", type.Id, "AB-1", "bea@andina.example", new DateOnly(2025, 1, 10), director.Id, operations.Id),
            Now);
        var employee = Employee.Create(
            company.Id,
            new EmployeeDetails(
                "Ana", "Gil", type.Id, "AB-2", "ana@andina.example", new DateOnly(2026, 3, 1), analyst.Id, night.Id,
                ManagerId: manager.Id),
            Now);

        await using var context = database.CreateAppContext(company.Id);
        context.AddRange(company, operations, warehouse, night, director, analyst, type, manager, employee);
        await context.SaveChangesAsync();

        return (company.Id, manager, employee);
    }
}

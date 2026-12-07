using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

/// <summary>The database keeps position names unique per company and each company's positions apart.</summary>
public class PositionPersistenceTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_company_cannot_repeat_a_name_even_with_other_letter_case()
    {
        var (company, _) = await CompanyWithPositionAsync();
        await using var context = database.CreateAppContext(company);
        context.Add(Position.Create(company, "ANALYST", Now));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        var violation = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, violation.SqlState);
        Assert.Equal("ix_positions_name", violation.ConstraintName);
    }

    [Fact]
    public async Task Another_company_may_use_the_same_name()
    {
        await CompanyWithPositionAsync();

        // The helper creates "Analyst" again, in a new company.
        await CompanyWithPositionAsync();
    }

    [Fact]
    public async Task Queries_return_only_the_tenant_positions()
    {
        var (companyA, positionA) = await CompanyWithPositionAsync();
        await CompanyWithPositionAsync();
        await using var context = database.CreateAppContext(companyA);

        var ids = await context.Set<Position>().Select(p => p.Id).ToListAsync();

        Assert.Equal([positionA.Id], ids);
    }

    [Fact]
    public async Task The_query_filter_isolates_without_row_level_security()
    {
        var (companyA, positionA) = await CompanyWithPositionAsync();
        await CompanyWithPositionAsync();

        // The administrator bypasses Row-Level Security, so only the query filter applies here.
        await using var context = DatabaseFixture.CreateContext(database.AdminConnectionString, companyA);

        var ids = await context.Set<Position>().Select(p => p.Id).ToListAsync();

        Assert.Equal([positionA.Id], ids);
    }

    [Fact]
    public async Task Row_level_security_hides_and_protects_another_tenant_positions()
    {
        var (companyA, positionA) = await CompanyWithPositionAsync();
        var (companyB, positionB) = await CompanyWithPositionAsync();

        await using (var context = database.CreateAppContext(companyA))
        {
            var ids = await context.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM positions").ToListAsync();
            var updated = await context.Database.ExecuteSqlAsync(
                $"UPDATE positions SET name = 'Stolen' WHERE id = {positionB.Id}");
            var deleted = await context.Database.ExecuteSqlAsync($"DELETE FROM positions WHERE id = {positionB.Id}");

            Assert.Equal([positionA.Id], ids);
            Assert.Equal(0, updated);
            Assert.Equal(0, deleted);
        }

        await using var owner = database.CreateAppContext(companyB);
        Assert.Equal(positionB.Name, (await owner.Set<Position>().SingleAsync()).Name);
    }

    [Fact]
    public async Task Inserting_or_moving_a_position_into_another_tenant_is_rejected()
    {
        var (companyA, positionA) = await CompanyWithPositionAsync();
        var (companyB, _) = await CompanyWithPositionAsync();
        await using var context = database.CreateAppContext(companyA);

        var moved = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlAsync(
            $"UPDATE positions SET tenant_id = {companyB} WHERE id = {positionA.Id}"));
        context.Add(Position.Create(companyB, "Intruder", Now));
        var inserted = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, moved.SqlState);
        Assert.Equal(
            PostgresErrorCodes.InsufficientPrivilege,
            Assert.IsType<PostgresException>(inserted.InnerException).SqlState);
    }

    [Fact]
    public async Task Without_a_tenant_no_position_is_visible()
    {
        await CompanyWithPositionAsync();
        await using var context = database.CreateAppContext();

        Assert.Empty(await context.Set<Position>().IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task The_application_role_has_only_data_access()
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT string_agg(privilege_type, ',' ORDER BY privilege_type) FROM information_schema.role_table_grants "
            + "WHERE table_name = 'positions' AND grantee = 'corehr_app'",
            connection);

        Assert.Equal("DELETE,INSERT,SELECT,UPDATE", await command.ExecuteScalarAsync() as string);
    }

    private async Task<(Guid CompanyId, Position Position)> CompanyWithPositionAsync()
    {
        var company = Company.Create($"positions-{Guid.NewGuid():N}", "Company", "UTC", "en", Now);
        var position = Position.Create(company.Id, "Analyst", Now);
        await using var context = database.CreateAppContext(company.Id);
        context.AddRange(company, position);
        await context.SaveChangesAsync();

        return (company.Id, position);
    }
}

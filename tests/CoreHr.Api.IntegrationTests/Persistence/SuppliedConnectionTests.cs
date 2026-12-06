using CoreHr.Application.Tenancy;
using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

public class SuppliedConnectionTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_context_never_reads_through_a_connection_that_carries_another_tenant()
    {
        var companyA = await CreateCompanyWithDepartmentAsync();
        var companyB = Guid.NewGuid();

        // The connection was opened outside the context, as another tenant: EF does not open it,
        // so the tenant of the context cannot be applied to it.
        await using var connection = new NpgsqlConnection(database.AppConnectionString);
        await connection.OpenAsync();
        await using (var command = new NpgsqlCommand($"SELECT set_config('app.tenant_id', '{companyA}', false)", connection))
        {
            await command.ExecuteNonQueryAsync();
        }

        await using var context = new CoreHrDbContext(
            new DbContextOptionsBuilder<CoreHrDbContext>().UseNpgsql(connection).Options,
            new FixedTenant(companyB));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => context.Departments.IgnoreQueryFilters().ToListAsync());
    }

    private async Task<Guid> CreateCompanyWithDepartmentAsync()
    {
        var company = Company.Create($"supplied-{Guid.NewGuid():N}", "Test company", "UTC", "en", Now);

        await using var context = database.CreateAppContext(company.Id);
        context.AddRange(company, Department.Create(company.Id, "Finance", Now));
        await context.SaveChangesAsync();

        return company.Id;
    }

    private sealed record FixedTenant(Guid? TenantId) : ITenantContext;
}

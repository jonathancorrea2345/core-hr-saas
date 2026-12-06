using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

public class CompanyIsolationTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 15, 0, 0, TimeSpan.Zero);

    private Company _companyA = null!;
    private Company _companyB = null!;

    public async Task InitializeAsync()
    {
        _companyA = await CreateCompanyAsync();
        _companyB = await CreateCompanyAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Queries_return_only_the_tenant_company()
    {
        await using var context = database.CreateAppContext(_companyA.Id);

        var ids = await context.Companies.Select(c => c.Id).ToListAsync();

        Assert.Equal([_companyA.Id], ids);
    }

    [Fact]
    public async Task The_query_filter_isolates_without_row_level_security()
    {
        // The administrator bypasses Row-Level Security, so only the query filter applies here.
        await using var context = DatabaseFixture.CreateContext(database.AdminConnectionString, _companyA.Id);

        var ids = await context.Companies.Select(c => c.Id).ToListAsync();

        Assert.Equal([_companyA.Id], ids);
    }

    [Fact]
    public async Task Another_company_cannot_be_read_or_updated_by_id()
    {
        await using var context = database.CreateAppContext(_companyA.Id);
        var byId = context.Companies.Where(c => c.Id == _companyB.Id);

        Assert.Null(await byId.SingleOrDefaultAsync());
        Assert.Equal(0, await byId.ExecuteUpdateAsync(set => set.SetProperty(c => c.Name, "Stolen")));
        await AssertCompanyBIsUntouchedAsync();
    }

    [Fact]
    public async Task Row_level_security_holds_with_query_filters_disabled()
    {
        await using var context = database.CreateAppContext(_companyA.Id);
        var all = context.Companies.IgnoreQueryFilters();
        var byId = all.Where(c => c.Id == _companyB.Id);

        Assert.Equal([_companyA.Id], await all.Select(c => c.Id).ToListAsync());
        Assert.Equal(0, await byId.ExecuteUpdateAsync(set => set.SetProperty(c => c.Name, "Stolen")));
        await AssertCompanyBIsUntouchedAsync();
    }

    [Fact]
    public async Task Row_level_security_holds_with_raw_sql()
    {
        await using var context = database.CreateAppContext(_companyA.Id);

        var ids = await context.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM companies").ToListAsync();
        var updated = await context.Database.ExecuteSqlAsync(
            $"UPDATE companies SET name = 'Stolen' WHERE id = {_companyB.Id}");

        Assert.Equal([_companyA.Id], ids);
        Assert.Equal(0, updated);
        await AssertCompanyBIsUntouchedAsync();
    }

    [Fact]
    public async Task A_company_can_be_inserted_only_as_the_tenant_itself()
    {
        await using var context = database.CreateAppContext(_companyA.Id);
        context.Add(NewCompany());

        await AssertInsertRejectedAsync(context);
    }

    [Fact]
    public async Task A_company_cannot_take_the_identity_of_another_company()
    {
        await using var context = database.CreateAppContext(_companyA.Id);

        var exception = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlAsync(
            $"UPDATE companies SET id = {Guid.NewGuid()} WHERE id = {_companyA.Id}"));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
    }

    [Fact]
    public async Task Without_a_tenant_no_company_is_visible_and_inserts_are_rejected()
    {
        await using var context = database.CreateAppContext();

        Assert.Empty(await context.Companies.ToListAsync());
        Assert.Empty(await context.Companies.IgnoreQueryFilters().ToListAsync());

        context.Add(NewCompany());
        await AssertInsertRejectedAsync(context);
    }

    [Fact]
    public async Task A_company_can_update_itself()
    {
        await using (var context = database.CreateAppContext(_companyA.Id))
        {
            var updated = await context.Companies.ExecuteUpdateAsync(set => set.SetProperty(c => c.Name, "Renamed"));

            Assert.Equal(1, updated);
        }

        await using var reader = database.CreateAppContext(_companyA.Id);
        Assert.Equal("Renamed", (await reader.Companies.SingleAsync()).Name);
    }

    private static Company NewCompany() =>
        Company.Create($"company-isolation-{Guid.NewGuid():N}", "Test company", "UTC", "en", Now);

    private async Task<Company> CreateCompanyAsync()
    {
        var company = NewCompany();

        await using var context = database.CreateAppContext(company.Id);
        context.Add(company);
        await context.SaveChangesAsync();

        return company;
    }

    private async Task AssertCompanyBIsUntouchedAsync()
    {
        await using var context = database.CreateAppContext(_companyB.Id);

        var company = await context.Companies.SingleAsync();

        Assert.Equal(_companyB.Name, company.Name);
    }

    private static async Task AssertInsertRejectedAsync(CoreHrDbContext context)
    {
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Equal(
            PostgresErrorCodes.InsufficientPrivilege,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }
}

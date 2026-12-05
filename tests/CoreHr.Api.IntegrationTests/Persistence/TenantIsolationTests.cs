using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

public class TenantIsolationTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 15, 0, 0, TimeSpan.Zero);

    private Guid _companyA;
    private Guid _companyB;
    private Department _departmentA = null!;
    private Department _departmentB = null!;

    public async Task InitializeAsync()
    {
        (_companyA, _departmentA) = await CreateCompanyWithDepartmentAsync();
        (_companyB, _departmentB) = await CreateCompanyWithDepartmentAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Queries_return_only_the_tenant_departments()
    {
        await using var context = database.CreateAppContext(_companyA);

        var ids = await context.Departments.Select(d => d.Id).ToListAsync();

        Assert.Equal([_departmentA.Id], ids);
    }

    [Fact]
    public async Task The_query_filter_isolates_without_row_level_security()
    {
        // The administrator bypasses Row-Level Security, so only the query filter applies here.
        await using var context = DatabaseFixture.CreateContext(database.AdminConnectionString, _companyA);

        var ids = await context.Departments.Select(d => d.Id).ToListAsync();

        Assert.Equal([_departmentA.Id], ids);
    }

    [Fact]
    public async Task Another_tenant_department_cannot_be_read_updated_or_deleted_by_id()
    {
        await using var context = database.CreateAppContext(_companyA);
        var byId = context.Departments.Where(d => d.Id == _departmentB.Id);

        Assert.Null(await byId.SingleOrDefaultAsync());
        Assert.Equal(0, await byId.ExecuteUpdateAsync(set => set.SetProperty(d => d.Name, "Stolen")));
        Assert.Equal(0, await byId.ExecuteDeleteAsync());
        await AssertDepartmentBIsUntouchedAsync();
    }

    [Fact]
    public async Task Row_level_security_holds_with_query_filters_disabled()
    {
        await using var context = database.CreateAppContext(_companyA);
        var all = context.Departments.IgnoreQueryFilters();
        var byId = all.Where(d => d.Id == _departmentB.Id);

        Assert.Equal([_departmentA.Id], await all.Select(d => d.Id).ToListAsync());
        Assert.Equal(0, await byId.ExecuteUpdateAsync(set => set.SetProperty(d => d.Name, "Stolen")));
        Assert.Equal(0, await byId.ExecuteDeleteAsync());
        await AssertDepartmentBIsUntouchedAsync();
    }

    [Fact]
    public async Task Row_level_security_holds_with_raw_sql()
    {
        await using var context = database.CreateAppContext(_companyA);

        var ids = await context.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM departments").ToListAsync();
        var updated = await context.Database.ExecuteSqlAsync(
            $"UPDATE departments SET name = 'Stolen' WHERE id = {_departmentB.Id}");
        var deleted = await context.Database.ExecuteSqlAsync(
            $"DELETE FROM departments WHERE id = {_departmentB.Id}");

        Assert.Equal([_departmentA.Id], ids);
        Assert.Equal(0, updated);
        Assert.Equal(0, deleted);
        await AssertDepartmentBIsUntouchedAsync();
    }

    [Fact]
    public async Task Inserting_a_row_for_another_tenant_is_rejected()
    {
        await using var context = database.CreateAppContext(_companyA);

        await AssertInsertRejectedAsync(context, _companyB);
    }

    [Fact]
    public async Task Moving_a_row_to_another_tenant_is_rejected()
    {
        await using var context = database.CreateAppContext(_companyA);

        var exception = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlAsync(
            $"UPDATE departments SET tenant_id = {_companyB} WHERE id = {_departmentA.Id}"));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
    }

    [Fact]
    public async Task Without_a_tenant_nothing_is_visible_and_inserts_are_rejected()
    {
        await using var context = database.CreateAppContext();

        Assert.Empty(await context.Departments.ToListAsync());
        Assert.Empty(await context.Departments.IgnoreQueryFilters().ToListAsync());
        await AssertInsertRejectedAsync(context, _companyA);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reused_connection_does_not_keep_the_previous_tenant(bool noResetOnClose)
    {
        // One physical connection; "No Reset On Close" removes the driver's own cleanup.
        var connectionString = new NpgsqlConnectionStringBuilder(database.AppConnectionString)
        {
            MaxPoolSize = 1,
            NoResetOnClose = noResetOnClose,
            ApplicationName = $"reuse-{noResetOnClose}",
        }.ConnectionString;

        var first = await VisibleAsync(connectionString, _companyA);
        var second = await VisibleAsync(connectionString, null);
        var third = await VisibleAsync(connectionString, _companyB);

        Assert.Equal([_departmentA.Id], first.Ids);
        Assert.Empty(second.Ids);
        Assert.Equal([_departmentB.Id], third.Ids);
        Assert.Equal(first.Backend, second.Backend);
        Assert.Equal(first.Backend, third.Backend);
    }

    private async Task<(int Backend, List<Guid> Ids)> VisibleAsync(string connectionString, Guid? tenantId)
    {
        await using var context = database.CreateAppContext(tenantId, connectionString);

        var ids = await context.Departments.IgnoreQueryFilters().Select(d => d.Id).ToListAsync();
        var backend = await context.Database.SqlQuery<int>($"SELECT pg_backend_pid() AS \"Value\"").ToListAsync();

        return (backend.Single(), ids);
    }

    private async Task<(Guid CompanyId, Department Department)> CreateCompanyWithDepartmentAsync()
    {
        var company = Company.Create($"isolation-{Guid.NewGuid():N}", "Test company", "UTC", "en", Now);
        var department = Department.Create(company.Id, "Finance", Now);

        await using var context = database.CreateAppContext(company.Id);
        context.AddRange(company, department);
        await context.SaveChangesAsync();

        return (company.Id, department);
    }

    private async Task AssertDepartmentBIsUntouchedAsync()
    {
        await using var context = database.CreateAppContext(_companyB);

        var department = await context.Departments.SingleAsync(d => d.Id == _departmentB.Id);

        Assert.Equal(_departmentB.Name, department.Name);
    }

    private static async Task AssertInsertRejectedAsync(CoreHrDbContext context, Guid tenantId)
    {
        context.Add(Department.Create(tenantId, "Intruder", Now));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Equal(
            PostgresErrorCodes.InsufficientPrivilege,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }
}

using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Accounts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

public class AccountTenantLookupTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 15, 0, 0, TimeSpan.Zero);

    private Guid _company;
    private string _employeeEmail = null!;
    private string _platformEmail = null!;

    public async Task InitializeAsync()
    {
        var company = Company.Create($"lookup-{Guid.NewGuid():N}", "Test company", "UTC", "en", Now);
        _company = company.Id;
        _employeeEmail = $"employee-{Guid.NewGuid():N}@example.com";
        _platformEmail = $"platform-{Guid.NewGuid():N}@example.com";

        await using (var context = database.CreateAppContext(_company))
        {
            context.AddRange(company, Account.Create(_employeeEmail, AccountRole.Employee, _company));
            await context.SaveChangesAsync();
        }

        await using var platform = database.CreateAppContext();
        platform.Add(Account.Create(_platformEmail, AccountRole.PlatformAdmin, null));
        await platform.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Finds_the_company_of_an_email_before_any_company_is_known()
    {
        await using var context = database.CreateAppContext();

        var tenant = await new AccountTenantLookup(context).FindAsync(_employeeEmail, CancellationToken.None);

        Assert.Equal(_company, tenant);
    }

    [Fact]
    public async Task Ignores_the_case_and_the_spaces_of_the_email()
    {
        await using var context = database.CreateAppContext();

        var tenant = await new AccountTenantLookup(context)
            .FindAsync($"  {_employeeEmail.ToUpperInvariant()} ", CancellationToken.None);

        Assert.Equal(_company, tenant);
    }

    [Fact]
    public async Task Finds_no_company_for_an_unknown_email_or_for_the_platform_admin()
    {
        await using var context = database.CreateAppContext();
        var lookup = new AccountTenantLookup(context);

        Assert.Null(await lookup.FindAsync("nobody@example.com", CancellationToken.None));
        Assert.Null(await lookup.FindAsync(_platformEmail, CancellationToken.None));
    }

    [Fact]
    public async Task The_lookup_cannot_be_used_to_inject_sql()
    {
        await using var context = database.CreateAppContext();

        var tenant = await new AccountTenantLookup(context)
            .FindAsync("x' OR '1'='1", CancellationToken.None);

        Assert.Null(tenant);
    }

    [Fact]
    public async Task The_function_runs_with_the_rights_of_the_schema_owner_and_a_fixed_search_path()
    {
        var definition = await ScalarAsync<string>(
            """
            SELECT pg_get_userbyid(proowner) || '|' || prosecdef::text || '|' || array_to_string(proconfig, ',')
            FROM pg_proc WHERE proname = 'find_account_tenant'
            """);

        Assert.Equal("corehr_migrator|true|search_path=pg_catalog, public", definition);
    }

    [Fact]
    public async Task Only_the_application_role_can_run_the_function()
    {
        await ExecuteAsync("CREATE ROLE lookup_outsider LOGIN PASSWORD 'outsider' NOSUPERUSER");
        var outsider = new NpgsqlConnectionStringBuilder(database.AdminConnectionString)
        {
            Username = "lookup_outsider",
            Password = "outsider",
        }.ConnectionString;

        await using var connection = new NpgsqlConnection(outsider);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT find_account_tenant('A@B.C')", connection);

        var exception = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteScalarAsync());

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
    }

    [Fact]
    public async Task The_application_role_cannot_replace_the_function()
    {
        await using var context = database.CreateAppContext();

        var exception = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlRawAsync(
            "CREATE OR REPLACE FUNCTION find_account_tenant(p text) RETURNS uuid LANGUAGE sql AS 'SELECT NULL::uuid'"));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
    }

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

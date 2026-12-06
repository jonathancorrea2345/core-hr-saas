using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Accounts;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

public class PlatformCompanyFunctionsTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    private Guid _platformAccount;

    public async Task InitializeAsync()
    {
        var platform = Account.Create($"platform-{Guid.NewGuid():N}@example.com", AccountRole.PlatformAdmin, null);
        _platformAccount = platform.Id;

        await using var context = database.CreateAppContext();
        context.Add(platform);
        await context.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task The_platform_registers_a_company_and_finds_it_in_the_list_without_any_company_set()
    {
        var company = NewCompany();

        await RegisterAsync(company);
        var listed = await ListAsync();

        var row = Assert.Single(listed, r => r.Id == company.Id);
        Assert.Equal((company.Identifier, "Test company", "Active"), (row.Identifier, row.Name, row.Status));
    }

    [Fact]
    public async Task The_list_exposes_only_company_data()
    {
        await using var connection = await OpenAppAsync();
        await using var command = new NpgsqlCommand("SELECT * FROM list_companies()", connection);
        await using var reader = await command.ExecuteReaderAsync();

        var columns = (await reader.GetColumnSchemaAsync()).Select(column => column.ColumnName);

        Assert.Equal(["id", "identifier", "name", "status", "created_at"], columns);
    }

    [Fact]
    public async Task A_duplicate_identifier_is_rejected()
    {
        var company = NewCompany();
        await RegisterAsync(company);

        var exception = await Assert.ThrowsAsync<PostgresException>(
            () => RegisterAsync(Company.Create(company.Identifier, "Other", "UTC", "en", Now)));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
    }

    [Fact]
    public async Task Without_a_company_the_platform_still_reads_no_company_data()
    {
        var company = NewCompany();
        await RegisterAsync(company);
        await using (var context = database.CreateAppContext(company.Id))
        {
            context.AddRange(
                Account.Create($"admin-{Guid.NewGuid():N}@example.com", AccountRole.CompanyAdmin, company.Id),
                Department.Create(company.Id, "Finance", Now));
            await context.SaveChangesAsync();
        }

        Assert.Equal(0, await CountAsync("SELECT count(*) FROM companies"));
        Assert.Equal(0, await CountAsync("SELECT count(*) FROM accounts WHERE tenant_id IS NOT NULL"));
        Assert.Equal(0, await CountAsync("SELECT count(*) FROM departments"));
    }

    [Fact]
    public async Task Suspending_changes_the_status_and_records_who_when_and_what()
    {
        var company = NewCompany();
        await RegisterAsync(company);

        var result = await SetStatusAsync(company.Id, "Suspended");

        Assert.Equal("changed", result);
        Assert.Equal("Suspended", await AdminScalarAsync<string>($"SELECT status FROM companies WHERE id = '{company.Id}'"));
        var entry = await AdminScalarAsync<string>(
            $"""
            SELECT tenant_id || '|' || account_id || '|' || action || '|' || field || '|' || old_value || '|' || new_value
            FROM audit_entries WHERE tenant_id = '{company.Id}'
            """);
        Assert.Equal($"{company.Id}|{_platformAccount}|company.suspended|status|Active|Suspended", entry);
    }

    [Fact]
    public async Task Reactivating_records_the_change_too()
    {
        var company = NewCompany();
        await RegisterAsync(company);
        await SetStatusAsync(company.Id, "Suspended");

        var result = await SetStatusAsync(company.Id, "Active");

        Assert.Equal("changed", result);
        Assert.Equal(
            2,
            await AdminScalarAsync<long>($"SELECT count(*) FROM audit_entries WHERE tenant_id = '{company.Id}'"));
        Assert.Equal(
            "company.reactivated,company.suspended",
            await AdminScalarAsync<string>(
                $"SELECT string_agg(action, ',' ORDER BY action) FROM audit_entries WHERE tenant_id = '{company.Id}'"));
    }

    [Fact]
    public async Task Repeating_the_same_status_changes_and_records_nothing()
    {
        var company = NewCompany();
        await RegisterAsync(company);

        var result = await SetStatusAsync(company.Id, "Active");

        Assert.Equal("unchanged", result);
        Assert.Equal(
            0,
            await AdminScalarAsync<long>($"SELECT count(*) FROM audit_entries WHERE tenant_id = '{company.Id}'"));
    }

    [Fact]
    public async Task An_unknown_company_is_reported_as_not_found()
    {
        Assert.Equal("not_found", await SetStatusAsync(Guid.NewGuid(), "Suspended"));
    }

    [Fact]
    public async Task An_unknown_status_is_rejected()
    {
        var company = NewCompany();
        await RegisterAsync(company);

        var exception = await Assert.ThrowsAsync<PostgresException>(() => SetStatusAsync(company.Id, "Banana"));

        Assert.Equal(PostgresErrorCodes.InvalidParameterValue, exception.SqlState);
    }

    [Fact]
    public async Task Only_a_platform_admin_account_can_change_a_status_and_nothing_is_recorded_otherwise()
    {
        var company = NewCompany();
        await RegisterAsync(company);
        var companyAdmin = Account.Create($"admin-{Guid.NewGuid():N}@example.com", AccountRole.CompanyAdmin, company.Id);
        await using (var context = database.CreateAppContext(company.Id))
        {
            context.Add(companyAdmin);
            await context.SaveChangesAsync();
        }

        foreach (var account in new[] { companyAdmin.Id, Guid.NewGuid() })
        {
            var exception = await Assert.ThrowsAsync<PostgresException>(
                () => SetStatusAsync(company.Id, "Suspended", account));

            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
        }

        Assert.Equal("Active", await AdminScalarAsync<string>($"SELECT status FROM companies WHERE id = '{company.Id}'"));
        Assert.Equal(0, await AdminScalarAsync<long>($"SELECT count(*) FROM audit_entries WHERE tenant_id = '{company.Id}'"));
    }

    [Theory]
    [InlineData("list_companies")]
    [InlineData("register_company")]
    [InlineData("set_company_status")]
    public async Task Each_function_runs_with_the_rights_of_the_schema_owner_and_a_fixed_search_path(string name)
    {
        var definition = await AdminScalarAsync<string>(
            $"""
            SELECT pg_get_userbyid(proowner) || '|' || prosecdef::text || '|' || array_to_string(proconfig, ',')
            FROM pg_proc WHERE proname = '{name}'
            """);

        Assert.Equal("corehr_migrator|true|search_path=pg_catalog, public", definition);
    }

    [Theory]
    [InlineData("SELECT * FROM list_companies()")]
    [InlineData("SELECT register_company(gen_random_uuid(), 'x', 'x', 'UTC', 'es', now())")]
    [InlineData("SELECT set_company_status(gen_random_uuid(), 'Suspended', gen_random_uuid(), now())")]
    public async Task Only_the_application_role_can_run_the_functions(string call)
    {
        await AdminExecuteAsync("DROP ROLE IF EXISTS platform_outsider");
        await AdminExecuteAsync("CREATE ROLE platform_outsider LOGIN PASSWORD 'outsider' NOSUPERUSER");
        var outsider = new NpgsqlConnectionStringBuilder(database.AdminConnectionString)
        {
            Username = "platform_outsider",
            Password = "outsider",
        }.ConnectionString;

        await using var connection = new NpgsqlConnection(outsider);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(call, connection);

        var exception = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteScalarAsync());

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
    }

    private static Company NewCompany() =>
        Company.Create($"platform-{Guid.NewGuid():N}", "Test company", "UTC", "es", Now);

    private async Task RegisterAsync(Company company)
    {
        await using var connection = await OpenAppAsync();
        await using var command = new NpgsqlCommand(
            "SELECT register_company(@id, @identifier, @name, @time_zone, @language, @created_at)",
            connection);
        command.Parameters.AddWithValue("id", company.Id);
        command.Parameters.AddWithValue("identifier", company.Identifier);
        command.Parameters.AddWithValue("name", company.Name);
        command.Parameters.AddWithValue("time_zone", company.TimeZone);
        command.Parameters.AddWithValue("language", company.DefaultLanguage);
        command.Parameters.AddWithValue("created_at", company.CreatedAt);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<List<(Guid Id, string Identifier, string Name, string Status)>> ListAsync()
    {
        await using var connection = await OpenAppAsync();
        await using var command = new NpgsqlCommand("SELECT id, identifier, name, status FROM list_companies()", connection);
        await using var reader = await command.ExecuteReaderAsync();

        var rows = new List<(Guid, string, string, string)>();
        while (await reader.ReadAsync())
        {
            rows.Add((reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
        }

        return rows;
    }

    private async Task<string> SetStatusAsync(Guid companyId, string status, Guid? account = null)
    {
        await using var connection = await OpenAppAsync();
        await using var command = new NpgsqlCommand(
            "SELECT set_company_status(@id, @status, @account, @at)",
            connection);
        command.Parameters.AddWithValue("id", companyId);
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("account", account ?? _platformAccount);
        command.Parameters.AddWithValue("at", Now);

        return (string)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> CountAsync(string sql)
    {
        await using var connection = await OpenAppAsync();
        await using var command = new NpgsqlCommand(sql, connection);

        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<NpgsqlConnection> OpenAppAsync()
    {
        var connection = new NpgsqlConnection(database.AppConnectionString);
        await connection.OpenAsync();

        return connection;
    }

    private async Task<T> AdminScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);

        return (T)(await command.ExecuteScalarAsync())!;
    }

    private async Task AdminExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

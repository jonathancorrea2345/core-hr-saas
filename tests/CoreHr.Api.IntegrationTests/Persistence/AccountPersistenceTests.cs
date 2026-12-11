using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

public class AccountPersistenceTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 15, 0, 0, TimeSpan.Zero);

    private Guid _companyA;
    private Guid _companyB;
    private Account _adminA = null!;
    private Account _adminB = null!;
    private Account _platformAdmin = null!;

    public async Task InitializeAsync()
    {
        _companyA = await CreateCompanyAsync();
        _companyB = await CreateCompanyAsync();
        _adminA = await SaveAccountAsync(NewEmail(), AccountRole.CompanyAdmin, _companyA);
        _adminB = await SaveAccountAsync(NewEmail(), AccountRole.CompanyAdmin, _companyB);
        _platformAdmin = await SaveAccountAsync(NewEmail(), AccountRole.PlatformAdmin, null);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public void A_company_account_requires_a_company()
    {
        Assert.Throws<ArgumentException>(() => Account.Create("a@example.com", AccountRole.Hr, null));
    }

    [Fact]
    public void The_platform_admin_cannot_belong_to_a_company()
    {
        Assert.Throws<ArgumentException>(() => Account.Create("a@example.com", AccountRole.PlatformAdmin, Guid.NewGuid()));
    }

    [Fact]
    public void An_account_is_identified_by_its_normalized_email()
    {
        var account = Account.Create("  Jane.Doe@Example.com ", AccountRole.Employee, Guid.NewGuid());

        Assert.Equal("jane.doe@example.com", account.Email);
        Assert.Equal("jane.doe@example.com", account.UserName);
        Assert.Equal("JANE.DOE@EXAMPLE.COM", account.NormalizedEmail);
        Assert.True(account.LockoutEnabled);
    }

    [Fact]
    public async Task Accounts_are_stored_with_their_role_and_company()
    {
        await using var company = database.CreateAppContext(_companyA);
        await using var platform = database.CreateAppContext();

        var stored = await company.Accounts.SingleAsync(a => a.Id == _adminA.Id);
        var storedPlatform = await platform.Accounts.SingleAsync(a => a.Id == _platformAdmin.Id);

        Assert.Equal(AccountRole.CompanyAdmin, stored.Role);
        Assert.Equal(_companyA, stored.TenantId);
        Assert.Equal(AccountRole.PlatformAdmin, storedPlatform.Role);
        Assert.Null(storedPlatform.TenantId);
    }

    [Fact]
    public async Task A_company_sees_only_its_own_accounts()
    {
        await using var context = database.CreateAppContext(_companyA);

        var ids = await context.Accounts.Select(a => a.Id).ToListAsync();

        Assert.Equal([_adminA.Id], ids);
    }

    [Fact]
    public async Task Without_a_company_only_platform_accounts_are_visible()
    {
        await using var context = database.CreateAppContext();

        var ids = await context.Accounts.Select(a => a.Id).ToListAsync();

        Assert.Contains(_platformAdmin.Id, ids);
        Assert.DoesNotContain(_adminA.Id, ids);
        Assert.DoesNotContain(_adminB.Id, ids);
    }

    [Fact]
    public async Task The_query_filter_isolates_without_row_level_security()
    {
        await using var context = DatabaseFixture.CreateContext(database.AdminConnectionString, _companyA);

        var ids = await context.Accounts.Select(a => a.Id).ToListAsync();

        Assert.Equal([_adminA.Id], ids);
    }

    [Fact]
    public async Task Row_level_security_holds_with_query_filters_disabled_and_raw_sql()
    {
        await using var context = database.CreateAppContext(_companyA);

        var filtered = await context.Accounts.IgnoreQueryFilters().Select(a => a.Id).ToListAsync();
        var raw = await context.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM accounts").ToListAsync();
        var updated = await context.Database.ExecuteSqlAsync(
            $"UPDATE accounts SET role = 'PlatformAdmin' WHERE id = {_adminB.Id}");

        Assert.Equal([_adminA.Id], filtered);
        Assert.Equal([_adminA.Id], raw);
        Assert.Equal(0, updated);
    }

    [Fact]
    public async Task An_account_cannot_be_inserted_for_another_company()
    {
        await using var context = database.CreateAppContext(_companyA);
        context.Add(Account.Create(NewEmail(), AccountRole.Employee, _companyB));

        await AssertInsertRejectedAsync(context);
    }

    [Fact]
    public async Task A_company_cannot_create_a_platform_admin()
    {
        await using var context = database.CreateAppContext(_companyA);
        context.Add(Account.Create(NewEmail(), AccountRole.PlatformAdmin, null));

        await AssertInsertRejectedAsync(context);
    }

    [Fact]
    public async Task An_account_cannot_move_to_another_company()
    {
        await using var context = database.CreateAppContext(_companyA);

        var exception = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlAsync(
            $"UPDATE accounts SET tenant_id = {_companyB} WHERE id = {_adminA.Id}"));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
    }

    [Fact]
    public async Task An_email_is_unique_across_all_companies()
    {
        var email = NewEmail();
        await SaveAccountAsync(email, AccountRole.Employee, _companyA);

        await using var context = database.CreateAppContext(_companyB);
        context.Add(Account.Create(email, AccountRole.Employee, _companyB));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Equal(
            PostgresErrorCodes.UniqueViolation,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task The_application_role_cannot_delete_accounts()
    {
        await using var context = database.CreateAppContext(_companyA);

        var exception = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.ExecuteSqlAsync($"DELETE FROM accounts WHERE id = {_adminA.Id}"));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
    }

    [Fact]
    public async Task Only_the_accounts_table_is_created_for_identity()
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT string_agg(table_name, ',' ORDER BY table_name) FROM information_schema.tables "
            + "WHERE table_schema = 'public'",
            connection);

        var tables = (string)(await command.ExecuteScalarAsync())!;

        Assert.Equal("__EFMigrationsHistory,accounts,audit_entries,companies,departments,employee_assignments,employee_photos,employee_terminations,employees,identity_document_types,news_images,news_items,positions", tables);
    }

    private static string NewEmail() => $"user-{Guid.NewGuid():N}@example.com";

    private async Task<Guid> CreateCompanyAsync()
    {
        var company = Company.Create($"accounts-{Guid.NewGuid():N}", "Test company", "UTC", "en", Now);

        await using var context = database.CreateAppContext(company.Id);
        context.Add(company);
        await context.SaveChangesAsync();

        return company.Id;
    }

    private async Task<Account> SaveAccountAsync(string email, AccountRole role, Guid? companyId)
    {
        var account = Account.Create(email, role, companyId);
        account.PasswordHash = "not-a-real-hash";

        await using var context = database.CreateAppContext(companyId);
        context.Add(account);
        await context.SaveChangesAsync();

        return account;
    }

    private static async Task AssertInsertRejectedAsync(CoreHrDbContext context)
    {
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Equal(
            PostgresErrorCodes.InsufficientPrivilege,
            Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }
}

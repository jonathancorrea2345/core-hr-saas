using CoreHr.Domain.Accounts;
using CoreHr.Domain.Auditing;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Accounts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoreHr.Api.IntegrationTests.Persistence;

public class AuditEntryTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    private Company _companyA = null!;
    private Company _companyB = null!;
    private Account _adminA = null!;
    private Account _adminB = null!;

    public async Task InitializeAsync()
    {
        (_companyA, _adminA) = await CreateCompanyWithAdminAsync();
        (_companyB, _adminB) = await CreateCompanyWithAdminAsync();

        await AddEntryAsync(_companyA, _adminA, "name");
        await AddEntryAsync(_companyB, _adminB, "time_zone");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task A_company_reads_only_its_own_entries()
    {
        await using var context = database.CreateAppContext(_companyA.Id);

        var fields = await context.AuditEntries.Select(entry => entry.Field).ToListAsync();

        Assert.Equal(["name"], fields);
    }

    [Fact]
    public async Task Row_level_security_holds_with_query_filters_disabled()
    {
        await using var context = database.CreateAppContext(_companyA.Id);

        var tenants = await context.AuditEntries.IgnoreQueryFilters().Select(entry => entry.TenantId).Distinct().ToListAsync();

        Assert.Equal([_companyA.Id], tenants);
    }

    [Fact]
    public async Task Without_a_company_no_entry_is_visible()
    {
        await using var context = database.CreateAppContext();

        Assert.Empty(await context.AuditEntries.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task An_entry_for_another_company_is_rejected()
    {
        await using var context = database.CreateAppContext(_companyA.Id);
        context.Add(AuditEntry.Create(_companyB.Id, _adminA.Id, Now, AuditEntry.CompanyConfigured, "name", "a", "b"));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ((PostgresException)exception.InnerException!).SqlState);
    }

    [Theory]
    [InlineData("UPDATE audit_entries SET new_value = 'tampered'")]
    [InlineData("DELETE FROM audit_entries")]
    public async Task Entries_cannot_be_modified_or_deleted(string sql)
    {
        await using var context = database.CreateAppContext(_companyA.Id);

        var exception = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlRawAsync(sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
    }

    [Fact]
    public async Task An_entry_keeps_its_values_and_a_utc_moment()
    {
        await using var context = database.CreateAppContext(_companyB.Id);

        var entry = await context.AuditEntries.SingleAsync();

        Assert.Equal((_adminB.Id, AuditEntry.CompanyConfigured, "time_zone", "old", "new"), (entry.AccountId, entry.Action, entry.Field, entry.OldValue, entry.NewValue));
        Assert.Equal(Now, entry.OccurredAt);
        Assert.Equal(TimeSpan.Zero, entry.OccurredAt.Offset);
    }

    [Fact]
    public async Task An_account_created_with_a_given_password_must_change_it_and_others_do_not()
    {
        var initial = Account.Create($"initial-{Guid.NewGuid():N}@example.com", AccountRole.CompanyAdmin, _companyA.Id, mustChangePassword: true);
        var regular = Account.Create($"regular-{Guid.NewGuid():N}@example.com", AccountRole.Employee, _companyA.Id);
        await using (var context = database.CreateAppContext(_companyA.Id))
        {
            context.AddRange(initial, regular);
            await context.SaveChangesAsync();
        }

        await using var read = database.CreateAppContext(_companyA.Id);
        var flags = await read.Accounts
            .Where(account => account.Id == initial.Id || account.Id == regular.Id)
            .ToDictionaryAsync(account => account.Id, account => account.MustChangePassword);

        Assert.True(flags[initial.Id]);
        Assert.False(flags[regular.Id]);
    }

    private async Task<(Company, Account)> CreateCompanyWithAdminAsync()
    {
        var company = Company.Create($"audit-{Guid.NewGuid():N}", "Test company", "UTC", "es", Now);
        var admin = Account.Create($"admin-{Guid.NewGuid():N}@example.com", AccountRole.CompanyAdmin, company.Id);

        await using var context = database.CreateAppContext(company.Id);
        context.AddRange(company, admin);
        await context.SaveChangesAsync();

        return (company, admin);
    }

    private async Task AddEntryAsync(Company company, Account account, string field)
    {
        await using var context = database.CreateAppContext(company.Id);
        context.Add(AuditEntry.Create(company.Id, account.Id, Now, AuditEntry.CompanyConfigured, field, "old", "new"));
        await context.SaveChangesAsync();
    }
}

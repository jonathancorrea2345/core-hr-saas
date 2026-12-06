using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Contracts.Authentication;
using CoreHr.Contracts.Companies;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CoreHr.Api.IntegrationTests;

public sealed class CompanyConfigurationEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    private WebApplicationFactory<Program> _api = null!;

    public Task InitializeAsync()
    {
        _api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    // ---- Read

    [Fact]
    public async Task The_company_admin_reads_the_configuration_of_its_own_company()
    {
        var (company, _, admin) = await CompanyWithAdminAsync();

        var configuration = await admin.GetFromJsonAsync<CompanyConfigurationResponse>("/company");

        Assert.Equal(new CompanyConfigurationResponse(company.Identifier, company.Name, "UTC", "en"), configuration);
    }

    // ---- Edit

    [Fact]
    public async Task A_valid_edit_is_saved_and_returned()
    {
        var (company, _, admin) = await CompanyWithAdminAsync();
        var edit = new UpdateCompanyConfigurationRequest("New name", "America/Bogota", "es");

        var response = await admin.PutAsJsonAsync("/company", edit);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            new CompanyConfigurationResponse(company.Identifier, "New name", "America/Bogota", "es"),
            await response.Content.ReadFromJsonAsync<CompanyConfigurationResponse>());
        Assert.Equal(
            new CompanyConfigurationResponse(company.Identifier, "New name", "America/Bogota", "es"),
            await admin.GetFromJsonAsync<CompanyConfigurationResponse>("/company"));
    }

    [Fact]
    public async Task The_identifier_cannot_be_changed()
    {
        var (company, _, admin) = await CompanyWithAdminAsync();

        var response = await admin.PutAsJsonAsync(
            "/company",
            new { identifier = "hijacked", name = "New name", timeZone = "UTC", defaultLanguage = "en" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            company.Identifier,
            (await admin.GetFromJsonAsync<CompanyConfigurationResponse>("/company"))!.Identifier);
        Assert.Equal(1, await AdminScalarAsync<long>($"SELECT count(*) FROM companies WHERE identifier = '{company.Identifier}'"));
    }

    [Fact]
    public async Task An_edit_only_changes_the_company_of_the_account()
    {
        var (_, _, admin) = await CompanyWithAdminAsync();
        var (other, _, _) = await CompanyWithAdminAsync();

        await admin.PutAsJsonAsync("/company", new UpdateCompanyConfigurationRequest("Changed", "UTC", "es"));

        Assert.Equal(other.Name, await AdminScalarAsync<string>($"SELECT name FROM companies WHERE id = '{other.Id}'"));
    }

    [Theory]
    [InlineData(" ", "UTC", "en")]
    [InlineData("Name", "UTC", "fr")]
    [InlineData("Name", "Mars/Olympus_Mons", "en")]
    [InlineData(null, "UTC", "en")]
    [InlineData("Name", null, "en")]
    [InlineData("Name", "UTC", null)]
    public async Task Invalid_values_are_rejected_and_nothing_changes_or_is_recorded(string? name, string? timeZone, string? language)
    {
        var (company, _, admin) = await CompanyWithAdminAsync();

        var response = await admin.PutAsJsonAsync("/company", new { name, timeZone, defaultLanguage = language });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            new CompanyConfigurationResponse(company.Identifier, company.Name, "UTC", "en"),
            await admin.GetFromJsonAsync<CompanyConfigurationResponse>("/company"));
        Assert.Equal(0, await AuditCountAsync(company));
    }

    // ---- Audit

    [Fact]
    public async Task Each_changed_field_leaves_one_entry_with_the_account_the_old_and_the_new_value()
    {
        var (company, accountId, admin) = await CompanyWithAdminAsync();

        await admin.PutAsJsonAsync("/company", new UpdateCompanyConfigurationRequest("New name", "America/Bogota", "en"));

        Assert.Equal(
            $"name|{company.Name}|New name|{accountId}|company.configured,time_zone|UTC|America/Bogota|{accountId}|company.configured",
            await AdminScalarAsync<string>(
                $"""
                SELECT string_agg(field || '|' || old_value || '|' || new_value || '|' || account_id || '|' || action, ',' ORDER BY field)
                FROM audit_entries WHERE tenant_id = '{company.Id}'
                """));
        Assert.Equal(
            0,
            await AdminScalarAsync<long>(
                $"SELECT count(*) FROM audit_entries WHERE tenant_id = '{company.Id}' AND occurred_at > now() + interval '1 minute'"));
    }

    [Fact]
    public async Task Edits_at_the_same_moment_leave_a_chain_of_old_and_new_values()
    {
        var (company, _, admin) = await CompanyWithAdminAsync();
        var names = Enumerable.Range(0, 8).Select(i => $"Name {i}").ToList();

        await Task.WhenAll(names.Select(name =>
            admin.PutAsJsonAsync("/company", new UpdateCompanyConfigurationRequest(name, "UTC", "en"))));

        var entries = await AdminScalarAsync<string>(
            $"""
            SELECT string_agg(old_value || '>' || new_value, ',' ORDER BY occurred_at, id)
            FROM audit_entries WHERE tenant_id = '{company.Id}' AND field = 'name'
            """);
        var steps = entries.Split(',').Select(step => step.Split('>')).ToList();

        // Each edit started from what the previous one left, so no old value repeats and the last new value is the name.
        Assert.Equal(steps.Count, steps.Select(step => step[0]).Distinct().Count());
        Assert.Equal(
            steps[^1][1],
            await AdminScalarAsync<string>($"SELECT name FROM companies WHERE id = '{company.Id}'"));
    }

    [Fact]
    public async Task Saving_the_same_values_records_nothing()
    {
        var (company, _, admin) = await CompanyWithAdminAsync();

        var response = await admin.PutAsJsonAsync("/company", new UpdateCompanyConfigurationRequest(company.Name, "UTC", "en"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, await AuditCountAsync(company));
    }

    // ---- Roles

    [Fact]
    public async Task Only_the_company_admin_can_read_or_edit_the_configuration()
    {
        var (company, _, _) = await CompanyWithAdminAsync();
        var employee = await SignedInAsync(await CreateAccountAsync(AccountRole.Employee, company));
        var platform = await SignedInAsync(await CreateAccountAsync(AccountRole.PlatformAdmin, null));
        var anonymous = _api.CreateClient();
        var edit = new UpdateCompanyConfigurationRequest("Changed", "UTC", "es");

        foreach (var (client, expected) in new[]
                 {
                     (employee, HttpStatusCode.Forbidden),
                     (platform, HttpStatusCode.Forbidden),
                     (anonymous, HttpStatusCode.Unauthorized),
                 })
        {
            Assert.Equal(expected, (await client.GetAsync("/company")).StatusCode);
            Assert.Equal(expected, (await client.PutAsJsonAsync("/company", edit)).StatusCode);
        }

        Assert.Equal(company.Name, await AdminScalarAsync<string>($"SELECT name FROM companies WHERE id = '{company.Id}'"));
        Assert.Equal(0, await AuditCountAsync(company));
    }

    // ---- Helpers

    private async Task<(Company Company, Guid AccountId, HttpClient Client)> CompanyWithAdminAsync()
    {
        var company = Company.Create($"config-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
        await using (var context = database.CreateAppContext(company.Id))
        {
            context.Add(company);
            await context.SaveChangesAsync();
        }

        var email = await CreateAccountAsync(AccountRole.CompanyAdmin, company);
        var accountId = Guid.Parse(await AdminScalarAsync<string>(
            $"SELECT id::text FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'"));

        return (company, accountId, await SignedInAsync(email));
    }

    private async Task<string> CreateAccountAsync(AccountRole role, Company? company)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";

        using var scope = _api.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = company?.Id;
        var created = await scope.ServiceProvider.GetRequiredService<UserManager<Account>>()
            .CreateAsync(Account.Create(email, role, company?.Id), Password);
        Assert.True(created.Succeeded);

        return email;
    }

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private Task<long> AuditCountAsync(Company company) =>
        AdminScalarAsync<long>($"SELECT count(*) FROM audit_entries WHERE tenant_id = '{company.Id}'");

    private async Task<T> AdminScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);

        return (T)(await command.ExecuteScalarAsync())!;
    }

    private sealed record TokenResponse(string AccessToken);
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Contracts.Authentication;
using CoreHr.Contracts.Companies;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Companies;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CoreHr.Api.IntegrationTests;

public sealed class PlatformCompaniesEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private const string InitialPassword = "Initial-Horse-7!";
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _platform = null!;
    private Guid _platformAccountId;

    public async Task InitializeAsync()
    {
        _api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString));

        var email = await CreateAccountAsync(AccountRole.PlatformAdmin, null);
        _platform = await SignedInAsync(email, Password);
        _platformAccountId = Guid.Parse(await AdminScalarAsync<string>(
            $"SELECT id::text FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'"));
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    // ---- Register

    [Fact]
    public async Task The_platform_admin_registers_a_company_and_its_admin_can_sign_in()
    {
        var request = NewRequest();

        var response = await _platform.PostAsJsonAsync("/companies", request);
        var created = await response.Content.ReadFromJsonAsync<CompanyResponse>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal((request.Identifier, request.Name, "Active"), (created!.Identifier, created.Name, created.Status));

        var admin = await SignedInAsync(request.AdminEmail, InitialPassword);
        var me = await admin.GetFromJsonAsync<CurrentAccountResponse>("/auth/me");
        Assert.Equal(new CurrentAccountResponse(request.AdminEmail, "CompanyAdmin", request.Name, MustChangePassword: true), me);
    }

    [Fact]
    public async Task A_registered_company_starts_with_its_two_document_types()
    {
        var request = NewRequest() with { DefaultLanguage = "es" };

        var response = await _platform.PostAsJsonAsync("/companies", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(
            "Documento nacional de identidad,Pasaporte",
            await AdminScalarAsync<string>(
                "SELECT string_agg(t.name, ',' ORDER BY t.name) FROM identity_document_types t "
                + $"JOIN companies c ON c.id = t.tenant_id WHERE c.identifier = '{request.Identifier}'"));
    }

    [Fact]
    public async Task The_identifier_is_stored_in_lower_case_and_rejected_when_it_repeats_in_any_case()
    {
        var request = NewRequest();
        await _platform.PostAsJsonAsync("/companies", request with { Identifier = request.Identifier.ToUpperInvariant() });

        var again = await _platform.PostAsJsonAsync("/companies", NewRequest() with { Identifier = request.Identifier });
        var listed = await ListAsync();

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Single(listed, c => c.Identifier == request.Identifier);
    }

    [Fact]
    public async Task A_duplicate_identifier_creates_no_account()
    {
        var first = NewRequest();
        await _platform.PostAsJsonAsync("/companies", first);
        var second = NewRequest() with { Identifier = first.Identifier };

        await _platform.PostAsJsonAsync("/companies", second);

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(second.AdminEmail, InitialPassword)).StatusCode);
    }

    [Fact]
    public async Task An_email_that_already_has_an_account_is_rejected_and_no_company_is_left_behind()
    {
        var existing = await CreateAccountAsync(AccountRole.Employee, await CreateCompanyAsync());
        var request = NewRequest() with { AdminEmail = existing };

        var response = await _platform.PostAsJsonAsync("/companies", request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.DoesNotContain(await ListAsync(), c => c.Identifier == request.Identifier);
        Assert.Equal(
            0,
            await AdminScalarAsync<long>($"SELECT count(*) FROM companies WHERE identifier = '{request.Identifier}'"));
    }

    [Theory]
    [InlineData("", "Acme", "UTC", "es", "a@example.com", "Initial-Horse-7!")]
    [InlineData("acme", " ", "UTC", "es", "a@example.com", "Initial-Horse-7!")]
    [InlineData("acme", "Acme", "Mars/Olympus_Mons", "es", "a@example.com", "Initial-Horse-7!")]
    [InlineData("acme", "Acme", "UTC", "fr", "a@example.com", "Initial-Horse-7!")]
    [InlineData("acme", "Acme", "UTC", "es", "not-an-email", "Initial-Horse-7!")]
    [InlineData("acme", "Acme", "UTC", "es", "a@example.com", "weak")]
    public async Task Invalid_data_is_rejected_and_nothing_is_created(
        string identifier, string name, string timeZone, string language, string email, string password)
    {
        var suffix = Guid.NewGuid().ToString("N");
        var uniqueIdentifier = identifier.Length == 0 ? identifier : $"{identifier}-{suffix}";
        var uniqueEmail = email.Contains('@') ? $"{suffix}.{email}" : email;
        var request = new RegisterCompanyRequest(uniqueIdentifier, name, timeZone, language, uniqueEmail, password);

        var response = await _platform.PostAsJsonAsync("/companies", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            0,
            await AdminScalarAsync<long>($"SELECT count(*) FROM companies WHERE identifier = '{uniqueIdentifier}'"));
    }

    [Theory]
    [InlineData("adminEmail")]
    [InlineData("adminPassword")]
    [InlineData("name")]
    public async Task A_missing_field_is_rejected_and_nothing_is_created(string missing)
    {
        var request = NewRequest();
        var body = new Dictionary<string, string?>
        {
            ["identifier"] = request.Identifier,
            ["name"] = request.Name,
            ["timeZone"] = request.TimeZone,
            ["defaultLanguage"] = request.DefaultLanguage,
            ["adminEmail"] = request.AdminEmail,
            ["adminPassword"] = request.AdminPassword,
            [missing] = null,
        };

        var response = await _platform.PostAsJsonAsync("/companies", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            0,
            await AdminScalarAsync<long>($"SELECT count(*) FROM companies WHERE identifier = '{request.Identifier}'"));
    }

    [Fact]
    public async Task Registering_leaves_the_connection_acting_for_no_company()
    {
        using var scope = _api.Services.CreateScope();
        var registration = scope.ServiceProvider.GetRequiredService<CompanyRegistration>();
        var request = NewRequest();

        var result = await registration.RegisterAsync(
            new RegisterCompany(request.Identifier, request.Name, request.TimeZone, request.DefaultLanguage, request.AdminEmail, request.AdminPassword),
            CancellationToken.None);
        var setting = await scope.ServiceProvider.GetRequiredService<CoreHrDbContext>().Database
            .SqlQueryRaw<string>("SELECT current_setting('app.tenant_id', true) AS \"Value\"")
            .SingleAsync();

        Assert.Equal(RegistrationStatus.Registered, result.Status);
        Assert.Equal(string.Empty, setting);
    }

    // ---- List

    [Fact]
    public async Task The_list_shows_every_company_with_only_company_data()
    {
        var active = await CreateCompanyAsync();
        var suspended = await CreateCompanyAsync();
        await SetStatusAsync(suspended, suspended: true);

        var response = await _platform.GetAsync("/companies");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var companies = json.RootElement.EnumerateArray().ToList();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(companies, c => c.GetProperty("id").GetGuid() == active.Id && c.GetProperty("status").GetString() == "Active");
        Assert.Contains(companies, c => c.GetProperty("id").GetGuid() == suspended.Id && c.GetProperty("status").GetString() == "Suspended");
        Assert.All(
            companies,
            c => Assert.Equal(
                ["createdAt", "id", "identifier", "name", "status"],
                c.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)));
    }

    // ---- Roles

    [Fact]
    public async Task Only_the_platform_admin_can_manage_companies()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(await CreateAccountAsync(AccountRole.CompanyAdmin, company), Password);
        var anonymous = _api.CreateClient();

        foreach (var (client, expected) in new[] { (admin, HttpStatusCode.Forbidden), (anonymous, HttpStatusCode.Unauthorized) })
        {
            Assert.Equal(expected, (await client.GetAsync("/companies")).StatusCode);
            Assert.Equal(expected, (await client.PostAsJsonAsync("/companies", NewRequest())).StatusCode);
            Assert.Equal(expected, (await client.PostAsync($"/companies/{company.Id}/suspend", null)).StatusCode);
            Assert.Equal(expected, (await client.PostAsync($"/companies/{company.Id}/reactivate", null)).StatusCode);
        }

        Assert.Equal("Active", await AdminScalarAsync<string>($"SELECT status FROM companies WHERE id = '{company.Id}'"));
    }

    // ---- Suspend and reactivate

    [Fact]
    public async Task Suspending_stops_sign_in_and_open_sessions_and_keeps_the_data()
    {
        var company = await CreateCompanyAsync();
        var email = await CreateAccountAsync(AccountRole.CompanyAdmin, company);
        var session = await SignedInAsync(email, Password);

        var response = await _platform.PostAsync($"/companies/{company.Id}/suspend", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await session.GetAsync("/auth/me")).StatusCode);
        Assert.Contains(await ListAsync(), c => c.Id == company.Id && c.Status == "Suspended");
        Assert.Equal(1, await AdminScalarAsync<long>($"SELECT count(*) FROM accounts WHERE tenant_id = '{company.Id}'"));
    }

    [Fact]
    public async Task Reactivating_brings_the_company_back_with_its_data_intact()
    {
        var company = await CreateCompanyAsync();
        var email = await CreateAccountAsync(AccountRole.CompanyAdmin, company);
        await _platform.PostAsync($"/companies/{company.Id}/suspend", null);

        var response = await _platform.PostAsync($"/companies/{company.Id}/reactivate", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, Password)).StatusCode);
        Assert.Contains(await ListAsync(), c => c.Id == company.Id && c.Status == "Active");
    }

    [Fact]
    public async Task Each_change_of_status_is_recorded_with_the_platform_admin_account()
    {
        var company = await CreateCompanyAsync();

        await _platform.PostAsync($"/companies/{company.Id}/suspend", null);
        await _platform.PostAsync($"/companies/{company.Id}/suspend", null);
        await _platform.PostAsync($"/companies/{company.Id}/reactivate", null);

        Assert.Equal(
            $"company.reactivated|{_platformAccountId},company.suspended|{_platformAccountId}",
            await AdminScalarAsync<string>(
                $"""
                SELECT string_agg(action || '|' || account_id, ',' ORDER BY action)
                FROM audit_entries WHERE tenant_id = '{company.Id}'
                """));
    }

    [Fact]
    public async Task An_unknown_company_is_not_found()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _platform.PostAsync($"/companies/{Guid.NewGuid()}/suspend", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _platform.PostAsync($"/companies/{Guid.NewGuid()}/reactivate", null)).StatusCode);
    }

    // ---- Helpers

    private static RegisterCompanyRequest NewRequest()
    {
        var suffix = Guid.NewGuid().ToString("N");

        return new RegisterCompanyRequest($"co-{suffix}", $"Company {suffix}", "America/Bogota", "es", $"admin-{suffix}@example.com", InitialPassword);
    }

    private async Task<List<CompanyResponse>> ListAsync() =>
        (await _platform.GetFromJsonAsync<List<CompanyResponse>>("/companies"))!;

    private async Task<Company> CreateCompanyAsync()
    {
        var company = Company.Create($"platform-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
        await using var context = database.CreateAppContext(company.Id);
        context.Add(company);
        await context.SaveChangesAsync();

        return company;
    }

    private async Task SetStatusAsync(Company company, bool suspended)
    {
        await using var context = database.CreateAppContext(company.Id);
        var tracked = context.Companies.Single();
        _ = suspended ? tracked.Suspend() : tracked.Reactivate();
        await context.SaveChangesAsync();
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

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        _api.CreateClient().PostAsJsonAsync("/auth/login", new LoginRequest(email, password));

    private async Task<HttpClient> SignedInAsync(string email, string password)
    {
        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, password));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private async Task<T> AdminScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);

        return (T)(await command.ExecuteScalarAsync())!;
    }

    private sealed record TokenResponse(string AccessToken);
}

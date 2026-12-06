using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Contracts.Authentication;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CoreHr.Api.IntegrationTests;

/// <summary>What happens to a session that is still valid when the account or its company changes.</summary>
public sealed class AccountSessionTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private const string NewPassword = "Another-Horse-10!";
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    private WebApplicationFactory<Program> _api = null!;

    public Task InitializeAsync()
    {
        _api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString)
            // The API has no other protected endpoint yet, so the tests add one to see what is blocked.
            .ConfigureTestServices(services => services.AddTransient<Microsoft.AspNetCore.Hosting.IStartupFilter, ProbeEndpoint>()));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    // ---- Revalidation on every request

    [Fact]
    public async Task A_suspended_company_loses_its_open_sessions_and_gets_them_back_when_reactivated()
    {
        var company = await CreateCompanyAsync();
        var email = await CreateAccountAsync(AccountRole.CompanyAdmin, company);
        var client = await SignedInAsync(email);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/auth/me")).StatusCode);

        await SetStatusAsync(company, suspended: true);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/probe")).StatusCode);

        await SetStatusAsync(company, suspended: false);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Suspending_one_company_does_not_affect_another()
    {
        var suspended = await CreateCompanyAsync();
        var other = await CreateCompanyAsync();
        var client = await SignedInAsync(await CreateAccountAsync(AccountRole.CompanyAdmin, other));

        await SetStatusAsync(suspended, suspended: true);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/auth/me")).StatusCode);
    }

    [Fact]
    public async Task An_account_that_no_longer_exists_loses_its_open_session()
    {
        var company = await CreateCompanyAsync();
        var email = await CreateAccountAsync(AccountRole.Employee, company);
        var client = await SignedInAsync(email);

        await AdminExecuteAsync($"DELETE FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/auth/me")).StatusCode);
    }

    [Fact]
    public async Task A_stale_token_does_not_stop_a_new_sign_in()
    {
        var company = await CreateCompanyAsync();
        var gone = await CreateAccountAsync(AccountRole.Employee, company);
        var staleClient = await SignedInAsync(gone);
        var other = await CreateAccountAsync(AccountRole.Employee, company);
        await AdminExecuteAsync($"DELETE FROM accounts WHERE normalized_email = '{gone.ToUpperInvariant()}'");

        var response = await staleClient.PostAsJsonAsync("/auth/login", new LoginRequest(other, Password));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_platform_admin_does_not_depend_on_any_company()
    {
        var company = await CreateCompanyAsync();
        var client = await SignedInAsync(await CreateAccountAsync(AccountRole.PlatformAdmin, null));

        await SetStatusAsync(company, suspended: true);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/auth/me")).StatusCode);
    }

    // ---- Password that someone else defined

    [Fact]
    public async Task An_account_with_an_initial_password_can_only_see_itself_and_change_the_password()
    {
        var email = await CreateAccountAsync(AccountRole.CompanyAdmin, await CreateCompanyAsync(), mustChangePassword: true);
        var client = await SignedInAsync(email);

        var me = await client.GetFromJsonAsync<CurrentAccountResponse>("/auth/me");
        var blocked = await client.GetAsync("/probe");

        Assert.True(me!.MustChangePassword);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Contains("change", await blocked.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Changing_the_initial_password_ends_the_obligation_and_replaces_the_password()
    {
        var email = await CreateAccountAsync(AccountRole.CompanyAdmin, await CreateCompanyAsync(), mustChangePassword: true);
        var client = await SignedInAsync(email);

        var changed = await client.PostAsJsonAsync("/auth/change-password", new ChangePasswordRequest(Password, NewPassword));

        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.False((await client.GetFromJsonAsync<CurrentAccountResponse>("/auth/me"))!.MustChangePassword);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/probe")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, Password)).StatusCode);
    }

    [Fact]
    public async Task A_wrong_current_password_changes_nothing()
    {
        var email = await CreateAccountAsync(AccountRole.CompanyAdmin, await CreateCompanyAsync(), mustChangePassword: true);
        var client = await SignedInAsync(email);

        var response = await client.PostAsJsonAsync("/auth/change-password", new ChangePasswordRequest("Wrong-Horse-1", NewPassword));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await client.GetFromJsonAsync<CurrentAccountResponse>("/auth/me"))!.MustChangePassword);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, Password)).StatusCode);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("alllowercase1!")]
    [InlineData("Correct-Horse-9")]
    public async Task A_new_password_that_breaks_the_rules_or_repeats_the_current_one_is_rejected(string newPassword)
    {
        var email = await CreateAccountAsync(AccountRole.CompanyAdmin, await CreateCompanyAsync(), mustChangePassword: true);
        var client = await SignedInAsync(email);

        var response = await client.PostAsJsonAsync("/auth/change-password", new ChangePasswordRequest(Password, newPassword));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await client.GetFromJsonAsync<CurrentAccountResponse>("/auth/me"))!.MustChangePassword);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, Password)).StatusCode);
    }

    [Fact]
    public async Task Five_wrong_current_passwords_lock_the_account_even_for_the_right_one()
    {
        var email = await CreateAccountAsync(AccountRole.Employee, await CreateCompanyAsync());
        var client = await SignedInAsync(email);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var wrong = await client.PostAsJsonAsync("/auth/change-password", new ChangePasswordRequest("Wrong-Horse-1", NewPassword));
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        var correct = await client.PostAsJsonAsync("/auth/change-password", new ChangePasswordRequest(Password, NewPassword));

        Assert.Equal(HttpStatusCode.BadRequest, correct.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Wrong_passwords_at_sign_in_and_when_changing_it_share_one_count()
    {
        var email = await CreateAccountAsync(AccountRole.Employee, await CreateCompanyAsync());
        var client = await SignedInAsync(email);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            await LoginAsync(email, "Wrong-Horse-1");
        }

        for (var attempt = 0; attempt < 2; attempt++)
        {
            await client.PostAsJsonAsync("/auth/change-password", new ChangePasswordRequest("Wrong-Horse-1", NewPassword));
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, Password)).StatusCode);
    }

    [Fact]
    public async Task A_correct_change_clears_the_failed_attempts()
    {
        var email = await CreateAccountAsync(AccountRole.Employee, await CreateCompanyAsync());
        var client = await SignedInAsync(email);
        for (var attempt = 0; attempt < 4; attempt++)
        {
            await client.PostAsJsonAsync("/auth/change-password", new ChangePasswordRequest("Wrong-Horse-1", NewPassword));
        }

        var changed = await client.PostAsJsonAsync("/auth/change-password", new ChangePasswordRequest(Password, NewPassword));

        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal(
            0,
            await AdminScalarAsync<int>($"SELECT access_failed_count FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'"));
    }

    [Fact]
    public async Task An_account_without_the_obligation_can_change_its_password_too()
    {
        var email = await CreateAccountAsync(AccountRole.Employee, await CreateCompanyAsync());
        var client = await SignedInAsync(email);

        var response = await client.PostAsJsonAsync("/auth/change-password", new ChangePasswordRequest(Password, NewPassword));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Changing_the_password_requires_a_session()
    {
        var response = await _api.CreateClient().PostAsJsonAsync("/auth/change-password", new ChangePasswordRequest(Password, NewPassword));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Changing_the_password_leaves_other_accounts_alone()
    {
        var company = await CreateCompanyAsync();
        var first = await CreateAccountAsync(AccountRole.Employee, company);
        var second = await CreateAccountAsync(AccountRole.Employee, company);
        var client = await SignedInAsync(first);

        await client.PostAsJsonAsync("/auth/change-password", new ChangePasswordRequest(Password, NewPassword));

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(second, Password)).StatusCode);
    }

    // ---- Helpers

    private async Task<Company> CreateCompanyAsync()
    {
        var company = Company.Create($"session-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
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

    private async Task<string> CreateAccountAsync(AccountRole role, Company? company, bool mustChangePassword = false)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";

        using var scope = _api.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = company?.Id;
        var created = await scope.ServiceProvider.GetRequiredService<UserManager<Account>>()
            .CreateAsync(Account.Create(email, role, company?.Id, mustChangePassword), Password);
        Assert.True(created.Succeeded);

        return email;
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        _api.CreateClient().PostAsJsonAsync("/auth/login", new LoginRequest(email, password));

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private async Task AdminExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<T> AdminScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);

        return (T)(await command.ExecuteScalarAsync())!;
    }

    private sealed record TokenResponse(string AccessToken);

    private sealed class ProbeEndpoint : Microsoft.AspNetCore.Hosting.IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseEndpoints(endpoints => endpoints.MapGet("/probe", () => "ok").RequireAuthorization());
        };
    }
}

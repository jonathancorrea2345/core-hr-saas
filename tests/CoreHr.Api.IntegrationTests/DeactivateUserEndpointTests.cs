using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CoreHr.Api.IntegrationTests.Mail;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Application.Mail;
using CoreHr.Contracts.Authentication;
using CoreHr.Contracts.Users;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CoreHr.Api.IntegrationTests;

/// <summary>Deactivating an account for good, and the rule that a company keeps an active Company Admin.</summary>
public sealed class DeactivateUserEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    private readonly CapturingMailSender _mail = new();
    private WebApplicationFactory<Program> _api = null!;

    public Task InitializeAsync()
    {
        _api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString)
            .UseSetting("Web:BaseUrl", "https://web.example")
            .ConfigureTestServices(services => services.AddSingleton<IMailSender>(_mail)));

        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task An_active_account_is_deactivated_and_the_list_says_so()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var target = await CreateAccountAsync(AccountRole.Employee, company);

        var response = await admin.Client.PostAsync($"/users/{await IdOfAsync(target)}/deactivation", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(await IsDeactivatedAsync(target));
        var users = await admin.Client.GetFromJsonAsync<List<UserResponse>>("/users");
        Assert.Contains(users!, user => user.Email == target && user.Status == "Deactivated");
    }

    [Fact]
    public async Task A_pending_account_can_be_deactivated_which_cancels_its_invitation()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var email = $"invited-{Guid.NewGuid():N}@example.com";
        await admin.Client.PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, "Hr"));

        var response = await admin.Client.PostAsync($"/users/{await IdOfAsync(email)}/deactivation", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var users = await admin.Client.GetFromJsonAsync<List<UserResponse>>("/users");
        Assert.Contains(users!, user => user.Email == email && user.Status == "Deactivated");
    }

    [Fact]
    public async Task Deactivating_twice_is_a_conflict_and_audits_once()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var target = await CreateAccountAsync(AccountRole.Employee, company);
        var id = await IdOfAsync(target);
        await admin.Client.PostAsync($"/users/{id}/deactivation", null);

        var again = await admin.Client.PostAsync($"/users/{id}/deactivation", null);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(1, await CountAsync($"SELECT count(*) FROM audit_entries WHERE action = 'account.deactivated' AND field = '{id}'"));
    }

    [Fact]
    public async Task An_account_of_another_company_and_an_unknown_one_get_the_same_not_found()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var foreign = await CreateAccountAsync(AccountRole.Employee, await CreateCompanyAsync());

        var ofOther = await admin.Client.PostAsync($"/users/{await IdOfAsync(foreign)}/deactivation", null);
        var unknown = await admin.Client.PostAsync($"/users/{Guid.NewGuid()}/deactivation", null);

        Assert.Equal(HttpStatusCode.NotFound, ofOther.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(await ofOther.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
        Assert.False(await IsDeactivatedAsync(foreign));
    }

    [Fact]
    public async Task Only_a_company_admin_can_deactivate()
    {
        var company = await CreateCompanyAsync();
        var target = await CreateAccountAsync(AccountRole.Employee, company);
        var id = await IdOfAsync(target);

        foreach (var role in new[] { AccountRole.Hr, AccountRole.Manager, AccountRole.Employee })
        {
            var other = await SignedInAsync(role, company);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.Client.PostAsync($"/users/{id}/deactivation", null)).StatusCode);
        }

        var platform = await SignedInAsync(AccountRole.PlatformAdmin, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await platform.Client.PostAsync($"/users/{id}/deactivation", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateClient().PostAsync($"/users/{id}/deactivation", null)).StatusCode);
        Assert.False(await IsDeactivatedAsync(target));
    }

    [Fact]
    public async Task The_deactivation_is_audited_with_who_and_which_account_but_without_the_email()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var target = await CreateAccountAsync(AccountRole.Employee, company);
        var id = await IdOfAsync(target);

        await admin.Client.PostAsync($"/users/{id}/deactivation", null);

        var entry = await QueryRowAsync(
            $"SELECT tenant_id, account_id, field, old_value, new_value FROM audit_entries WHERE tenant_id = '{company.Id}' AND action = 'account.deactivated'");
        Assert.Equal(company.Id, (Guid)entry[0]);
        Assert.Equal(await IdOfAsync(admin.Email), (Guid)entry[1]);
        Assert.Equal(id.ToString(), entry[2]);
        Assert.DoesNotContain(target, string.Join("|", entry.Select(value => value.ToString())));
    }

    [Fact]
    public async Task The_email_of_a_deactivated_account_stays_taken()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var target = await CreateAccountAsync(AccountRole.Employee, company);
        await admin.Client.PostAsync($"/users/{await IdOfAsync(target)}/deactivation", null);

        var invite = await admin.Client.PostAsJsonAsync("/users/invitations", new InviteUserRequest(target, "Hr"));

        Assert.Equal(HttpStatusCode.Conflict, invite.StatusCode);
    }

    // ---- The last active Company Admin

    [Fact]
    public async Task The_only_active_company_admin_cannot_deactivate_themselves()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);

        var response = await admin.Client.PostAsync($"/users/{await IdOfAsync(admin.Email)}/deactivation", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.False(await IsDeactivatedAsync(admin.Email));
        Assert.Equal(0, await CountAsync($"SELECT count(*) FROM audit_entries WHERE tenant_id = '{company.Id}' AND action = 'account.deactivated'"));
    }

    [Fact]
    public async Task With_another_active_company_admin_a_company_admin_can_deactivate_themselves()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        await CreateAccountAsync(AccountRole.CompanyAdmin, company);

        var response = await admin.Client.PostAsync($"/users/{await IdOfAsync(admin.Email)}/deactivation", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(await IsDeactivatedAsync(admin.Email));
    }

    [Fact]
    public async Task A_company_admin_who_has_not_accepted_yet_does_not_count_as_active()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        await admin.Client.PostAsJsonAsync("/users/invitations", new InviteUserRequest($"pending-{Guid.NewGuid():N}@example.com", "CompanyAdmin"));

        var response = await admin.Client.PostAsync($"/users/{await IdOfAsync(admin.Email)}/deactivation", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Two_company_admins_deactivating_each_other_at_once_leave_one_active()
    {
        var company = await CreateCompanyAsync();
        var first = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var second = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var firstId = await IdOfAsync(first.Email);
        var secondId = await IdOfAsync(second.Email);

        var results = await Task.WhenAll(
            first.Client.PostAsync($"/users/{secondId}/deactivation", null),
            second.Client.PostAsync($"/users/{firstId}/deactivation", null));

        Assert.Single(results, response => response.StatusCode == HttpStatusCode.NoContent);
        // The loser is refused either by the rule (409, it waited for the lock) or, when the winner had already
        // committed before its request began, because its own session ended (401). Both leave one Company Admin.
        Assert.Single(results, response => response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.Unauthorized);
        var active = await CountAsync(
            $"SELECT count(*) FROM accounts WHERE tenant_id = '{company.Id}' AND role = 'CompanyAdmin' AND deactivated_at IS NULL");
        Assert.Equal(1, active);
    }

    // ---- Helpers

    private sealed record Session(HttpClient Client, string Email);

    private async Task<Company> CreateCompanyAsync()
    {
        var company = Company.Create($"deact-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
        await using var context = database.CreateAppContext(company.Id);
        context.Add(company);
        await context.SaveChangesAsync();

        return company;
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

    private async Task<Session> SignedInAsync(AccountRole role, Company? company)
    {
        var email = await CreateAccountAsync(role, company);
        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return new Session(client, email);
    }

    private async Task<Guid> IdOfAsync(string email) =>
        (Guid)(await QueryRowAsync($"SELECT id FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'"))[0];

    private async Task<bool> IsDeactivatedAsync(string email) =>
        (await QueryRowAsync($"SELECT deactivated_at FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'"))[0] is not DBNull;

    private async Task<int> CountAsync(string sql) => (int)(long)(await QueryRowAsync(sql))[0];

    private async Task<object[]> QueryRowAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        var values = new object[reader.FieldCount];
        reader.GetValues(values);

        return values;
    }

    private sealed record TokenResponse(string AccessToken);
}

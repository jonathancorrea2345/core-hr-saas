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

/// <summary>Changing the role of an account: who may, what it does to the sessions and the rule of the last Company Admin.</summary>
public sealed class ChangeUserRoleEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private const string NewPassword = "Another-Horse-10!";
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

    [Theory]
    [InlineData("CompanyAdmin")]
    [InlineData("Hr")]
    [InlineData("Manager")]
    public async Task The_role_of_an_active_account_changes_and_the_list_shows_it(string role)
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var target = await CreateAccountAsync(AccountRole.Employee, company);

        var response = await ChangeAsync(admin.Client, await IdOfAsync(target), role);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var users = await admin.Client.GetFromJsonAsync<List<UserResponse>>("/users");
        Assert.Contains(users!, user => user.Email == target && user.Role == role);
    }

    [Fact]
    public async Task The_sessions_of_the_account_end_and_the_next_one_has_the_new_role()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var target = await SignedInAsync(AccountRole.Employee, company);
        Assert.Equal(HttpStatusCode.OK, (await target.Client.GetAsync("/auth/me")).StatusCode);

        await ChangeAsync(admin.Client, await IdOfAsync(target.Email), "Manager");

        Assert.Equal(HttpStatusCode.Unauthorized, (await target.Client.GetAsync("/auth/me")).StatusCode);
        var again = await SignInAsync(target.Email);
        Assert.Equal("Manager", (await again.GetFromJsonAsync<CurrentAccountResponse>("/auth/me"))!.Role);
    }

    [Fact]
    public async Task A_new_company_admin_can_use_the_admin_endpoints_only_after_the_change()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var target = await SignedInAsync(AccountRole.Employee, company);
        Assert.Equal(HttpStatusCode.Forbidden, (await target.Client.GetAsync("/users")).StatusCode);

        await ChangeAsync(admin.Client, await IdOfAsync(target.Email), "CompanyAdmin");
        var promoted = await SignInAsync(target.Email);

        Assert.Equal(HttpStatusCode.OK, (await promoted.GetAsync("/users")).StatusCode);
    }

    [Theory]
    [InlineData("PlatformAdmin")]
    [InlineData("Boss")]
    [InlineData("")]
    public async Task A_role_that_is_not_a_company_role_is_rejected_and_nothing_changes(string role)
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var target = await CreateAccountAsync(AccountRole.Employee, company);

        var response = await ChangeAsync(admin.Client, await IdOfAsync(target), role);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Employee", await RoleOfAsync(target));
    }

    [Fact]
    public async Task The_same_role_is_accepted_without_closing_sessions_or_auditing()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var target = await SignedInAsync(AccountRole.Employee, company);

        var response = await ChangeAsync(admin.Client, await IdOfAsync(target.Email), "Employee");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await target.Client.GetAsync("/auth/me")).StatusCode);
        Assert.Equal(0, await CountAsync($"SELECT count(*) FROM audit_entries WHERE tenant_id = '{company.Id}' AND action = 'account.role_changed'"));
    }

    [Fact]
    public async Task A_pending_account_changes_role_and_keeps_its_invitation_working()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var email = $"invited-{Guid.NewGuid():N}@example.com";
        await admin.Client.PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, "Employee"));
        var token = TokenOf(_mail.Sent.Last(mail => mail.To == email));

        var response = await ChangeAsync(admin.Client, await IdOfAsync(email), "Manager");
        var accepted = await _api.CreateClient()
            .PostAsJsonAsync("/auth/accept-invitation", new AcceptInvitationRequest(email, token, NewPassword));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        var session = await SignInAsync(email, NewPassword);
        Assert.Equal("Manager", (await session.GetFromJsonAsync<CurrentAccountResponse>("/auth/me"))!.Role);
    }

    [Fact]
    public async Task A_deactivated_account_cannot_change_role()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var target = await CreateAccountAsync(AccountRole.Employee, company);
        var id = await IdOfAsync(target);
        await admin.Client.PostAsync($"/users/{id}/deactivation", null);

        var response = await ChangeAsync(admin.Client, id, "Hr");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Employee", await RoleOfAsync(target));
    }

    [Fact]
    public async Task An_account_of_another_company_and_an_unknown_one_get_the_same_not_found()
    {
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, await CreateCompanyAsync());
        var foreign = await CreateAccountAsync(AccountRole.Employee, await CreateCompanyAsync());

        var ofOther = await ChangeAsync(admin.Client, await IdOfAsync(foreign), "Hr");
        var unknown = await ChangeAsync(admin.Client, Guid.NewGuid(), "Hr");

        Assert.Equal(HttpStatusCode.NotFound, ofOther.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(await ofOther.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
        Assert.Equal("Employee", await RoleOfAsync(foreign));
    }

    [Fact]
    public async Task Only_a_company_admin_can_change_a_role()
    {
        var company = await CreateCompanyAsync();
        var target = await CreateAccountAsync(AccountRole.Employee, company);
        var id = await IdOfAsync(target);

        foreach (var role in new[] { AccountRole.Hr, AccountRole.Manager, AccountRole.Employee })
        {
            var other = await SignedInAsync(role, company);
            Assert.Equal(HttpStatusCode.Forbidden, (await ChangeAsync(other.Client, id, "CompanyAdmin")).StatusCode);
        }

        var platform = await SignedInAsync(AccountRole.PlatformAdmin, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await ChangeAsync(platform.Client, id, "CompanyAdmin")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ChangeAsync(_api.CreateClient(), id, "CompanyAdmin")).StatusCode);
        Assert.Equal("Employee", await RoleOfAsync(target));
    }

    [Fact]
    public async Task The_change_is_audited_with_who_which_account_and_the_old_and_new_role()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var target = await CreateAccountAsync(AccountRole.Employee, company);
        var id = await IdOfAsync(target);

        await ChangeAsync(admin.Client, id, "Manager");

        var entry = await QueryRowAsync(
            $"SELECT account_id, field, old_value, new_value FROM audit_entries WHERE tenant_id = '{company.Id}' AND action = 'account.role_changed'");
        Assert.Equal(await IdOfAsync(admin.Email), (Guid)entry[0]);
        Assert.Equal(id.ToString(), entry[1]);
        Assert.Equal("Employee", entry[2]);
        Assert.Equal("Manager", entry[3]);
        Assert.DoesNotContain(target, string.Join("|", entry.Select(value => value.ToString())));
    }

    // ---- The last active Company Admin

    [Fact]
    public async Task The_only_active_company_admin_cannot_take_their_own_admin_role_away()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);

        var response = await ChangeAsync(admin.Client, await IdOfAsync(admin.Email), "Hr");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("CompanyAdmin", await RoleOfAsync(admin.Email));
    }

    [Fact]
    public async Task With_another_active_company_admin_a_company_admin_can_become_something_else()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        await CreateAccountAsync(AccountRole.CompanyAdmin, company);

        var response = await ChangeAsync(admin.Client, await IdOfAsync(admin.Email), "Hr");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("Hr", await RoleOfAsync(admin.Email));
    }

    [Fact]
    public async Task A_company_admin_who_has_not_accepted_yet_does_not_count_as_active()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        await admin.Client.PostAsJsonAsync("/users/invitations", new InviteUserRequest($"pending-{Guid.NewGuid():N}@example.com", "CompanyAdmin"));

        var response = await ChangeAsync(admin.Client, await IdOfAsync(admin.Email), "Hr");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Two_company_admins_demoting_each_other_at_once_leave_one_company_admin()
    {
        var company = await CreateCompanyAsync();
        var first = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var second = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var firstId = await IdOfAsync(first.Email);
        var secondId = await IdOfAsync(second.Email);

        var results = await Task.WhenAll(ChangeAsync(first.Client, secondId, "Hr"), ChangeAsync(second.Client, firstId, "Hr"));

        Assert.Single(results, response => response.StatusCode == HttpStatusCode.NoContent);
        // The loser is refused either by the rule (409, it waited for the lock) or, when the winner had already
        // committed before its request began, because its own session ended (401). Both leave one Company Admin.
        Assert.Single(results, response => response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.Unauthorized);
        Assert.Equal(1, await CountAsync($"SELECT count(*) FROM accounts WHERE tenant_id = '{company.Id}' AND role = 'CompanyAdmin'"));
    }

    // ---- Helpers

    private sealed record Session(HttpClient Client, string Email);

    private static Task<HttpResponseMessage> ChangeAsync(HttpClient client, Guid id, string role) =>
        client.PutAsJsonAsync($"/users/{id}/role", new ChangeUserRoleRequest(role));

    private static string TokenOf(OutgoingMail mail)
    {
        var line = mail.Body.Split('\n').Select(text => text.Trim()).Single(text => text.StartsWith("https://", StringComparison.Ordinal));

        return System.Web.HttpUtility.ParseQueryString(new Uri(line).Query)["token"]!;
    }

    private async Task<Company> CreateCompanyAsync()
    {
        var company = Company.Create($"role-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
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

        return new Session(await SignInAsync(email), email);
    }

    private async Task<HttpClient> SignInAsync(string email, string password = Password)
    {
        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private async Task<Guid> IdOfAsync(string email) =>
        (Guid)(await QueryRowAsync($"SELECT id FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'"))[0];

    private async Task<string> RoleOfAsync(string email) =>
        (string)(await QueryRowAsync($"SELECT role FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'"))[0];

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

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

/// <summary>A Company Admin inviting a person: the account that is created, the mail that is sent and who may do it.</summary>
public sealed class InviteUserEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private const string WebBaseUrl = "https://web.example";
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    private readonly CapturingMailSender _mail = new();
    private WebApplicationFactory<Program> _api = null!;

    public Task InitializeAsync()
    {
        _api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString)
            .UseSetting("Web:BaseUrl", WebBaseUrl)
            .ConfigureTestServices(services => services.AddSingleton<IMailSender>(_mail)));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task An_invitation_creates_a_pending_account_in_the_company_of_the_admin_and_mails_the_link()
    {
        var company = await CreateCompanyAsync("en");
        var admin = await SignedInAsAsync(AccountRole.CompanyAdmin, company);
        var email = NewEmail();

        var response = await admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, "Hr"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = (await response.Content.ReadFromJsonAsync<UserResponse>())!;
        Assert.Equal(email, user.Email);
        Assert.Equal("Hr", user.Role);
        Assert.Equal("Pending", user.Status);
        var row = await AccountRowAsync(email);
        Assert.Equal(company.Id, row.TenantId);
        Assert.Equal("Hr", row.Role);
        Assert.Null(row.PasswordHash);
        Assert.False(row.MustChangePassword);
        var mail = Assert.Single(_mail.Sent, sent => sent.To == email);
        var link = LinkIn(mail);
        Assert.Equal($"{WebBaseUrl}/accept-invitation", link.GetLeftPart(UriPartial.Path));
        var query = System.Web.HttpUtility.ParseQueryString(link.Query);
        Assert.Equal(email, query["email"]);
        Assert.False(string.IsNullOrWhiteSpace(query["token"]));
    }

    [Theory]
    [InlineData("CompanyAdmin")]
    [InlineData("Hr")]
    [InlineData("Manager")]
    [InlineData("Employee")]
    public async Task Every_company_role_can_be_invited(string role)
    {
        var admin = await SignedInAsAsync(AccountRole.CompanyAdmin, await CreateCompanyAsync("en"));

        var response = await admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(NewEmail(), role));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(role, (await response.Content.ReadFromJsonAsync<UserResponse>())!.Role);
    }

    [Theory]
    [InlineData("PlatformAdmin")]
    [InlineData("Boss")]
    [InlineData("")]
    public async Task A_role_that_is_not_a_company_role_is_rejected_and_nothing_is_created(string role)
    {
        var admin = await SignedInAsAsync(AccountRole.CompanyAdmin, await CreateCompanyAsync("en"));
        var email = NewEmail();
        var before = _mail.Sent.Count;

        var response = await admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, role));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await CountAccountsAsync(email));
        Assert.Equal(before, _mail.Sent.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-email")]
    [InlineData("two@example.com, other@example.com")]
    public async Task A_missing_or_malformed_email_is_rejected_and_nothing_is_sent(string email)
    {
        var admin = await SignedInAsAsync(AccountRole.CompanyAdmin, await CreateCompanyAsync("en"));
        var before = _mail.Sent.Count;

        var response = await admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, "Hr"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, _mail.Sent.Count);
    }

    [Fact]
    public async Task An_email_that_has_an_account_is_refused_the_same_way_in_the_company_and_in_another()
    {
        var company = await CreateCompanyAsync("en");
        var other = await CreateCompanyAsync("en");
        var admin = await SignedInAsAsync(AccountRole.CompanyAdmin, company);
        var ownEmail = await CreateAccountAsync(AccountRole.Employee, company);
        var foreignEmail = await CreateAccountAsync(AccountRole.Employee, other);
        var before = _mail.Sent.Count;

        var own = await admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(ownEmail, "Hr"));
        var foreign = await admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(foreignEmail.ToUpperInvariant(), "Hr"));

        Assert.Equal(HttpStatusCode.Conflict, own.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, foreign.StatusCode);
        Assert.Equal(await own.Content.ReadAsStringAsync(), await foreign.Content.ReadAsStringAsync());
        Assert.Equal(before, _mail.Sent.Count);
        Assert.Equal(1, await CountAccountsAsync(foreignEmail));
    }

    [Fact]
    public async Task Only_a_company_admin_can_invite()
    {
        var company = await CreateCompanyAsync("en");
        var email = NewEmail();
        var before = _mail.Sent.Count;

        foreach (var role in new[] { AccountRole.Hr, AccountRole.Manager, AccountRole.Employee })
        {
            var client = await SignedInAsAsync(role, company);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, "Hr"))).StatusCode);
        }

        var platform = await SignedInAsAsync(AccountRole.PlatformAdmin, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await platform.PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, "Hr"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateClient().PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, "Hr"))).StatusCode);
        Assert.Equal(0, await CountAccountsAsync(email));
        Assert.Equal(before, _mail.Sent.Count);
    }

    [Fact]
    public async Task When_the_mail_cannot_be_sent_the_admin_is_told_and_the_account_stays_pending()
    {
        var admin = await SignedInAsAsync(AccountRole.CompanyAdmin, await CreateCompanyAsync("en"));
        var email = NewEmail();
        _mail.Failure = new InvalidOperationException("The mail server is down.");

        var response = await admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, "Hr"));
        _mail.Failure = null;

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal(1, await CountAccountsAsync(email));
        Assert.Null((await AccountRowAsync(email)).PasswordHash);
    }

    [Theory]
    [InlineData("en", "You have been invited to Core HR", "password")]
    [InlineData("es", "Te invitaron a Core HR", "contraseña")]
    public async Task The_mail_is_in_the_default_language_of_the_company(string language, string subject, string bodyWord)
    {
        var admin = await SignedInAsAsync(AccountRole.CompanyAdmin, await CreateCompanyAsync(language));
        var email = NewEmail();

        await admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, "Employee"));

        var mail = Assert.Single(_mail.Sent, sent => sent.To == email);
        Assert.Equal(subject, mail.Subject);
        Assert.Contains(bodyWord, mail.Body);
    }

    [Fact]
    public async Task The_link_points_at_the_configured_web_whatever_host_the_request_names()
    {
        var admin = await SignedInAsAsync(AccountRole.CompanyAdmin, await CreateCompanyAsync("en"));
        admin.DefaultRequestHeaders.Host = "evil.example";
        admin.DefaultRequestHeaders.Add("X-Forwarded-Host", "evil.example");
        var email = NewEmail();

        await admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, "Hr"));

        var mail = Assert.Single(_mail.Sent, sent => sent.To == email);
        Assert.Equal(new Uri(WebBaseUrl).Host, LinkIn(mail).Host);
        Assert.DoesNotContain("evil.example", mail.Body);
    }

    [Fact]
    public async Task The_invitation_is_audited_with_who_which_account_and_which_role_but_without_the_email()
    {
        var company = await CreateCompanyAsync("en");
        var adminEmail = await CreateAccountAsync(AccountRole.CompanyAdmin, company);
        var admin = await SignInAsync(adminEmail);
        var email = NewEmail();

        var response = await admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, "Manager"));
        var user = (await response.Content.ReadFromJsonAsync<UserResponse>())!;

        var entry = await QueryRowAsync(
            $"SELECT tenant_id, account_id, action, field, old_value, new_value FROM audit_entries WHERE tenant_id = '{company.Id}' AND action = 'account.invited'");
        Assert.Equal(company.Id, (Guid)entry[0]);
        Assert.Equal(await AccountIdAsync(adminEmail), (Guid)entry[1]);
        Assert.Equal(user.Id.ToString(), entry[3]);
        Assert.Equal(DBNull.Value, entry[4]);
        Assert.Equal("Manager", entry[5]);
        Assert.DoesNotContain(email, string.Join("|", entry.Select(value => value.ToString())));
    }

    // ---- Helpers

    private static string NewEmail() => $"invited-{Guid.NewGuid():N}@example.com";

    private static Uri LinkIn(OutgoingMail mail) =>
        new(mail.Body.Split('\n').Select(text => text.Trim()).Single(text => text.StartsWith("https://", StringComparison.Ordinal)));

    private async Task<Company> CreateCompanyAsync(string language)
    {
        var company = Company.Create($"invite-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", language, Now);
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

    private async Task<HttpClient> SignedInAsAsync(AccountRole role, Company? company) =>
        await SignInAsync(await CreateAccountAsync(role, company));

    private async Task<HttpClient> SignInAsync(string email)
    {
        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private sealed record AccountRow(Guid? TenantId, string Role, string? PasswordHash, bool MustChangePassword);

    private async Task<AccountRow> AccountRowAsync(string email)
    {
        var row = await QueryRowAsync(
            $"SELECT tenant_id, role, password_hash, must_change_password FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'");

        return new AccountRow(row[0] as Guid?, (string)row[1], row[2] as string, (bool)row[3]);
    }

    private async Task<int> CountAccountsAsync(string email) =>
        (int)(long)(await QueryRowAsync($"SELECT count(*) FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'"))[0];

    private async Task<Guid> AccountIdAsync(string email) =>
        (Guid)(await QueryRowAsync($"SELECT id FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'"))[0];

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

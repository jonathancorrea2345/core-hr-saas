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

/// <summary>
/// Every way into the system is closed for a deactivated account. The accounts here are marked straight in the
/// database, without changing the security stamp, so each test proves the door checks the deactivation itself.
/// </summary>
public sealed class DeactivatedAccountTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private const string NewPassword = "Another-Horse-10!";
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    private readonly CapturingMailSender _mail = new();
    private WebApplicationFactory<Program> _api = null!;
    private Company _company = null!;
    private HttpClient _admin = null!;

    public async Task InitializeAsync()
    {
        _api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString)
            .UseSetting("Web:BaseUrl", "https://web.example")
            .ConfigureTestServices(services => services.AddSingleton<IMailSender>(_mail)));
        _company = await CreateCompanyAsync();
        _admin = await SignInAsync(await CreateAccountAsync(AccountRole.CompanyAdmin));
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task A_deactivated_account_cannot_sign_in_and_is_answered_like_a_wrong_password()
    {
        var email = await CreateAccountAsync(AccountRole.Employee);
        await DeactivateInDatabaseAsync(email);
        var other = await CreateAccountAsync(AccountRole.Employee);

        var deactivated = await LoginAsync(email, Password);
        var wrong = await LoginAsync(other, "Wrong-Horse-1");

        Assert.Equal(HttpStatusCode.Unauthorized, deactivated.StatusCode);
        Assert.Equal(wrong.StatusCode, deactivated.StatusCode);
        Assert.Equal(await wrong.Content.ReadAsStringAsync(), await deactivated.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task An_open_session_of_a_deactivated_account_is_rejected_on_the_next_request()
    {
        var email = await CreateAccountAsync(AccountRole.Employee);
        var session = await SignInAsync(email);
        Assert.Equal(HttpStatusCode.OK, (await session.GetAsync("/auth/me")).StatusCode);

        await DeactivateInDatabaseAsync(email);

        Assert.Equal(HttpStatusCode.Unauthorized, (await session.GetAsync("/auth/me")).StatusCode);
    }

    [Fact]
    public async Task A_deactivated_account_gets_no_recovery_mail_and_the_same_answer_as_any_account()
    {
        var email = await CreateAccountAsync(AccountRole.Employee);
        var other = await CreateAccountAsync(AccountRole.Employee);
        await DeactivateInDatabaseAsync(email);
        var before = _mail.Sent.Count;

        var deactivated = await _api.CreateClient().PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest(email));
        var active = await _api.CreateClient().PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest(other));

        Assert.Equal(HttpStatusCode.Accepted, deactivated.StatusCode);
        Assert.Equal(await active.Content.ReadAsStringAsync(), await deactivated.Content.ReadAsStringAsync());
        Assert.DoesNotContain(_mail.Sent.Skip(before), mail => mail.To == email);
        Assert.Contains(_mail.Sent.Skip(before), mail => mail.To == other);
    }

    [Fact]
    public async Task A_recovery_link_sent_before_the_deactivation_no_longer_resets_the_password()
    {
        var email = await CreateAccountAsync(AccountRole.Employee);
        await _api.CreateClient().PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest(email));
        var token = TokenOf(_mail.Sent.Last(mail => mail.To == email));
        await DeactivateInDatabaseAsync(email);

        var response = await _api.CreateClient()
            .PostAsJsonAsync("/auth/reset-password", new ResetPasswordRequest(email, token, NewPassword));

        await AssertInvalidLinkAsync(response);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task An_invitation_link_sent_before_the_deactivation_no_longer_accepts()
    {
        var email = $"invited-{Guid.NewGuid():N}@example.com";
        await _admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, "Hr"));
        var token = TokenOf(_mail.Sent.Last(mail => mail.To == email));
        await DeactivateInDatabaseAsync(email);

        var response = await _api.CreateClient()
            .PostAsJsonAsync("/auth/accept-invitation", new AcceptInvitationRequest(email, token, NewPassword));

        await AssertInvalidLinkAsync(response);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task A_deactivated_account_cannot_have_its_invitation_resent()
    {
        var email = $"invited-{Guid.NewGuid():N}@example.com";
        await _admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, "Hr"));
        await DeactivateInDatabaseAsync(email);
        var before = _mail.Sent.Count;

        var response = await _admin.PostAsync($"/users/{await IdOfAsync(email)}/invitation", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(before, _mail.Sent.Count);
    }

    // ---- Helpers

    private static async Task AssertInvalidLinkAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("invalid or expired", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    private static string TokenOf(OutgoingMail mail)
    {
        var line = mail.Body.Split('\n').Select(text => text.Trim()).Single(text => text.StartsWith("https://", StringComparison.Ordinal));

        return System.Web.HttpUtility.ParseQueryString(new Uri(line).Query)["token"]!;
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        _api.CreateClient().PostAsJsonAsync("/auth/login", new LoginRequest(email, password));

    private async Task<HttpClient> SignInAsync(string email)
    {
        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private async Task<Company> CreateCompanyAsync()
    {
        var company = Company.Create($"deacc-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
        await using var context = database.CreateAppContext(company.Id);
        context.Add(company);
        await context.SaveChangesAsync();

        return company;
    }

    private async Task<string> CreateAccountAsync(AccountRole role)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";

        using var scope = _api.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = _company.Id;
        var created = await scope.ServiceProvider.GetRequiredService<UserManager<Account>>()
            .CreateAsync(Account.Create(email, role, _company.Id), Password);
        Assert.True(created.Succeeded);

        return email;
    }

    // Straight in the database: the security stamp stays as it was.
    private async Task DeactivateInDatabaseAsync(string email) =>
        await ExecuteAsync($"UPDATE accounts SET deactivated_at = now() WHERE normalized_email = '{email.ToUpperInvariant()}'");

    private async Task<Guid> IdOfAsync(string email)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"SELECT id FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'", connection);

        return (Guid)(await command.ExecuteScalarAsync())!;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    private sealed record TokenResponse(string AccessToken);
}

using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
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

/// <summary>Defining a password with the link of an invitation: single use, expiry, and what it refuses.</summary>
public sealed class AcceptInvitationEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private const string NewPassword = "Another-Horse-10!";
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    private readonly CapturingMailSender _mail = new();
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _admin = null!;
    private Company _company = null!;

    public async Task InitializeAsync()
    {
        _api = Create(_ => { });
        _company = await CreateCompanyAsync();
        _admin = await SignInAsync(await CreateAccountAsync(AccountRole.CompanyAdmin, _company));
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private WebApplicationFactory<Program> Create(Action<IServiceCollection> configure) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString)
            .UseSetting("Web:BaseUrl", "https://web.example")
            .ConfigureTestServices(services =>
            {
                services.AddSingleton<IMailSender>(_mail);
                configure(services);
            }));

    [Fact]
    public async Task A_valid_link_defines_the_password_and_activates_the_account()
    {
        var (email, token) = await InviteAsync();

        var response = await AcceptAsync(email, token, NewPassword);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, NewPassword)).StatusCode);
        var client = await SignInAsync(email, NewPassword);
        Assert.False((await client.GetFromJsonAsync<CurrentAccountResponse>("/auth/me"))!.MustChangePassword);
    }

    [Fact]
    public async Task The_link_works_only_once()
    {
        var (email, token) = await InviteAsync();
        await AcceptAsync(email, token, NewPassword);

        var again = await AcceptAsync(email, token, "Third-Horse-11!");

        await AssertInvalidLinkAsync(again);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task An_expired_link_is_rejected()
    {
        await using var expiring = Create(services =>
            services.Configure<InvitationTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromSeconds(-1)));
        var (email, token) = await InviteAsync();

        var response = await expiring.CreateClient()
            .PostAsJsonAsync("/auth/accept-invitation", new AcceptInvitationRequest(email, token, NewPassword));

        await AssertInvalidLinkAsync(response);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task The_invitation_lasts_seven_days()
    {
        Assert.Equal(TimeSpan.FromDays(7), new InvitationTokenProviderOptions().TokenLifespan);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_made_up_code_an_unknown_email_and_the_code_of_another_account_all_get_the_same_rejection()
    {
        var (first, firstToken) = await InviteAsync();
        var (second, _) = await InviteAsync();

        var made = await AcceptAsync(first, Base64Url.EncodeToString("not-a-real-code"u8), NewPassword);
        var garbage = await AcceptAsync(first, "***not base64***", NewPassword);
        var unknown = await AcceptAsync($"nobody-{Guid.NewGuid():N}@example.com", firstToken, NewPassword);
        var other = await AcceptAsync(second, firstToken, NewPassword);

        foreach (var response in new[] { made, garbage, unknown, other })
        {
            await AssertInvalidLinkAsync(response);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(second, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task A_recovery_code_does_not_work_as_an_invitation_and_an_invitation_does_not_work_as_a_recovery()
    {
        var (email, invitation) = await InviteAsync();
        await _api.CreateClient().PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest(email));
        var recovery = TokenOf(_mail.Sent.Last(sent => sent.To == email && sent.Body.Contains("reset-password")));

        await AssertInvalidLinkAsync(await AcceptAsync(email, recovery, NewPassword));
        var asRecovery = await _api.CreateClient()
            .PostAsJsonAsync("/auth/reset-password", new ResetPasswordRequest(email, invitation, NewPassword));

        await AssertInvalidLinkAsync(asRecovery);
        Assert.Equal(HttpStatusCode.NoContent, (await AcceptAsync(email, invitation, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task An_account_that_already_has_a_password_cannot_be_activated_again()
    {
        var email = await CreateAccountAsync(AccountRole.Employee, _company);
        string token;
        using (var scope = _api.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = _company.Id;
            var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
            token = await users.GenerateUserTokenAsync(
                (await users.FindByEmailAsync(email))!, InvitationTokenProviderOptions.ProviderName, "AcceptInvitation");
        }

        var response = await AcceptAsync(email, Base64Url.EncodeToString(Encoding.UTF8.GetBytes(token)), NewPassword);

        await AssertInvalidLinkAsync(response);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, NewPassword)).StatusCode);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("alllowercase1!")]
    public async Task A_password_that_breaks_the_rules_is_rejected_with_the_reason_and_the_link_still_works(string weak)
    {
        var (email, token) = await InviteAsync();

        var rejected = await AcceptAsync(email, token, weak);

        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        var problem = await rejected.Content.ReadAsStringAsync();
        Assert.DoesNotContain("invalid or expired", problem, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("assword", problem);
        Assert.Equal(HttpStatusCode.NoContent, (await AcceptAsync(email, token, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task A_missing_password_is_rejected_as_a_bad_request_and_the_link_still_works()
    {
        var (email, token) = await InviteAsync();

        var response = await _api.CreateClient().PostAsJsonAsync("/auth/accept-invitation", new { email, token });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AcceptAsync(email, token, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task A_missing_field_is_rejected_as_an_invalid_link()
    {
        var (email, _) = await InviteAsync();

        await AssertInvalidLinkAsync(await AcceptAsync(email, "", NewPassword));
        await AssertInvalidLinkAsync(await AcceptAsync("", "abc", NewPassword));
    }

    [Fact]
    public async Task A_pending_account_cannot_sign_in_and_gets_the_same_answer_as_a_wrong_password()
    {
        var (pending, _) = await InviteAsync();
        var active = await CreateAccountAsync(AccountRole.Employee, _company);

        var pendingAnswer = await LoginAsync(pending, Password);
        var wrongAnswer = await LoginAsync(active, "Wrong-Horse-1");

        Assert.Equal(HttpStatusCode.Unauthorized, pendingAnswer.StatusCode);
        Assert.Equal(wrongAnswer.StatusCode, pendingAnswer.StatusCode);
        Assert.Equal(await wrongAnswer.Content.ReadAsStringAsync(), await pendingAnswer.Content.ReadAsStringAsync());
    }

    // ---- Helpers

    private async Task AssertInvalidLinkAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("invalid or expired", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    private Task<HttpResponseMessage> AcceptAsync(string email, string token, string password) =>
        _api.CreateClient().PostAsJsonAsync("/auth/accept-invitation", new AcceptInvitationRequest(email, token, password));

    private async Task<(string Email, string Token)> InviteAsync()
    {
        var email = $"invited-{Guid.NewGuid():N}@example.com";
        var response = await _admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, "Hr"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (email, TokenOf(_mail.Sent.Last(sent => sent.To == email)));
    }

    private static string TokenOf(OutgoingMail mail)
    {
        var line = mail.Body.Split('\n').Select(text => text.Trim()).Single(text => text.StartsWith("https://", StringComparison.Ordinal));

        return System.Web.HttpUtility.ParseQueryString(new Uri(line).Query)["token"]!;
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        _api.CreateClient().PostAsJsonAsync("/auth/login", new LoginRequest(email, password));

    private async Task<HttpClient> SignInAsync(string email, string password = Password)
    {
        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private async Task<Company> CreateCompanyAsync()
    {
        var company = Company.Create($"accept-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
        await using var context = database.CreateAppContext(company.Id);
        context.Add(company);
        await context.SaveChangesAsync();

        return company;
    }

    private async Task<string> CreateAccountAsync(AccountRole role, Company company)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";

        using var scope = _api.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = company.Id;
        var created = await scope.ServiceProvider.GetRequiredService<UserManager<Account>>()
            .CreateAsync(Account.Create(email, role, company.Id), Password);
        Assert.True(created.Succeeded);

        return email;
    }

    private sealed record TokenResponse(string AccessToken);
}

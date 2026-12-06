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

namespace CoreHr.Api.IntegrationTests;

/// <summary>The list of accounts of the company and the resending of a pending invitation.</summary>
public sealed class UserListAndResendTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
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
        _admin = await SignInAsync(await CreateAccountAsync(AccountRole.CompanyAdmin, _company));
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task The_list_shows_the_accounts_of_the_company_with_email_role_and_status()
    {
        var active = await CreateAccountAsync(AccountRole.Manager, _company);
        var pending = await InviteAsync();

        var users = await _admin.GetFromJsonAsync<List<UserResponse>>("/users");

        Assert.Contains(users!, user => user.Email == active && user.Role == "Manager" && user.Status == "Active");
        Assert.Contains(users!, user => user.Email == pending && user.Role == "Hr" && user.Status == "Pending");
    }

    [Fact]
    public async Task The_list_has_only_the_accounts_of_the_company_of_the_caller()
    {
        var other = await CreateCompanyAsync();
        var foreign = await CreateAccountAsync(AccountRole.Employee, other);

        var users = await _admin.GetFromJsonAsync<List<UserResponse>>("/users");

        Assert.DoesNotContain(users!, user => user.Email == foreign);
        Assert.NotEmpty(users!);
    }

    [Fact]
    public async Task Only_a_company_admin_can_read_the_list_or_resend()
    {
        var pending = await InviteAsync();
        var id = await IdOfAsync(pending);

        foreach (var role in new[] { AccountRole.Hr, AccountRole.Manager, AccountRole.Employee })
        {
            var client = await SignInAsync(await CreateAccountAsync(role, _company));
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/users")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/users/{id}/invitation", null)).StatusCode);
        }

        var anonymous = _api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync($"/users/{id}/invitation", null)).StatusCode);
    }

    [Fact]
    public async Task Resending_mails_a_new_link_to_a_pending_account()
    {
        var pending = await InviteAsync();
        var before = _mail.Sent.Count(sent => sent.To == pending);

        var response = await _admin.PostAsync($"/users/{await IdOfAsync(pending)}/invitation", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(before + 1, _mail.Sent.Count(sent => sent.To == pending));
        Assert.NotEqual(TokenOf(_mail.Sent.Last(sent => sent.To == pending)), TokenOf(_mail.Sent.First(sent => sent.To == pending)));
    }

    [Fact]
    public async Task Using_either_link_spends_the_other()
    {
        var pending = await InviteAsync();
        await _admin.PostAsync($"/users/{await IdOfAsync(pending)}/invitation", null);
        var mails = _mail.Sent.Where(sent => sent.To == pending).ToList();
        var first = TokenOf(mails[0]);
        var second = TokenOf(mails[1]);

        var accepted = await _api.CreateClient()
            .PostAsJsonAsync("/auth/accept-invitation", new AcceptInvitationRequest(pending, second, NewPassword));
        var other = await _api.CreateClient()
            .PostAsJsonAsync("/auth/accept-invitation", new AcceptInvitationRequest(pending, first, "Third-Horse-11!"));

        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, other.StatusCode);
    }

    [Fact]
    public async Task Resending_to_an_account_that_is_already_active_is_refused_and_sends_nothing()
    {
        var active = await CreateAccountAsync(AccountRole.Employee, _company);
        var before = _mail.Sent.Count;

        var response = await _admin.PostAsync($"/users/{await IdOfAsync(active)}/invitation", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(before, _mail.Sent.Count);
    }

    [Fact]
    public async Task An_account_of_another_company_and_an_unknown_one_get_the_same_not_found()
    {
        var other = await CreateCompanyAsync();
        var foreign = await CreateAccountAsync(AccountRole.Employee, other);
        var before = _mail.Sent.Count;

        var ofOther = await _admin.PostAsync($"/users/{await IdOfAsync(foreign)}/invitation", null);
        var unknown = await _admin.PostAsync($"/users/{Guid.NewGuid()}/invitation", null);

        Assert.Equal(HttpStatusCode.NotFound, ofOther.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(await ofOther.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
        Assert.Equal(before, _mail.Sent.Count);
    }

    [Fact]
    public async Task When_the_mail_cannot_be_sent_on_resend_the_admin_is_told()
    {
        var pending = await InviteAsync();
        _mail.Failure = new InvalidOperationException("The mail server is down.");

        var response = await _admin.PostAsync($"/users/{await IdOfAsync(pending)}/invitation", null);
        _mail.Failure = null;

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }

    // ---- Helpers

    private static string TokenOf(OutgoingMail mail)
    {
        var line = mail.Body.Split('\n').Select(text => text.Trim()).Single(text => text.StartsWith("https://", StringComparison.Ordinal));

        return System.Web.HttpUtility.ParseQueryString(new Uri(line).Query)["token"]!;
    }

    private async Task<string> InviteAsync()
    {
        var email = $"invited-{Guid.NewGuid():N}@example.com";
        var response = await _admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(email, "Hr"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return email;
    }

    private async Task<Guid> IdOfAsync(string email)
    {
        await using var connection = new Npgsql.NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            $"SELECT id FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'", connection);

        return (Guid)(await command.ExecuteScalarAsync())!;
    }

    private async Task<Company> CreateCompanyAsync()
    {
        var company = Company.Create($"list-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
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

    private async Task<HttpClient> SignInAsync(string email)
    {
        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private sealed record TokenResponse(string AccessToken);
}

using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using CoreHr.Api.IntegrationTests.Mail;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Application.Mail;
using CoreHr.Contracts.Authentication;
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

/// <summary>Defining a new password with the link that was mailed.</summary>
public sealed class ResetPasswordEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private const string NewPassword = "Another-Horse-10!";
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    private readonly CapturingMailSender _mail = new();
    private WebApplicationFactory<Program> _api = null!;

    public Task InitializeAsync()
    {
        _api = Create(_ => { });
        return Task.CompletedTask;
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
    public async Task A_valid_link_defines_the_new_password()
    {
        var email = await CreateAccountAsync(AccountRole.Employee);
        var token = await RequestLinkAsync(email);

        var response = await ResetAsync(email, token, NewPassword);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, Password)).StatusCode);
    }

    [Fact]
    public async Task The_link_works_only_once()
    {
        var email = await CreateAccountAsync(AccountRole.Employee);
        var token = await RequestLinkAsync(email);
        await ResetAsync(email, token, NewPassword);

        var again = await ResetAsync(email, token, "Third-Horse-11!");

        await AssertInvalidLinkAsync(again);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task An_expired_link_is_rejected()
    {
        await using var expiring = Create(services =>
            services.Configure<PasswordRecoveryTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromSeconds(-1)));
        var email = await CreateAccountAsync(AccountRole.Employee);
        await expiring.CreateClient().PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest(email));
        var token = TokenOf(_mail.Sent.Last());

        var response = await expiring.CreateClient()
            .PostAsJsonAsync("/auth/reset-password", new ResetPasswordRequest(email, token, NewPassword));

        await AssertInvalidLinkAsync(response);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, Password)).StatusCode);
    }

    [Fact]
    public async Task A_made_up_code_an_unknown_email_and_the_code_of_another_account_all_get_the_same_rejection()
    {
        var first = await CreateAccountAsync(AccountRole.Employee);
        var second = await CreateAccountAsync(AccountRole.Employee);
        var firstToken = await RequestLinkAsync(first);

        var made = await ResetAsync(first, Base64Url.EncodeToString("not-a-real-code"u8), NewPassword);
        var garbage = await ResetAsync(first, "***not base64***", NewPassword);
        var unknown = await ResetAsync($"nobody-{Guid.NewGuid():N}@example.com", firstToken, NewPassword);
        var other = await ResetAsync(second, firstToken, NewPassword);

        foreach (var response in new[] { made, garbage, unknown, other })
        {
            await AssertInvalidLinkAsync(response);
        }

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(second, Password)).StatusCode);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("alllowercase1!")]
    public async Task A_password_that_breaks_the_rules_is_rejected_with_the_reason_and_the_link_still_works(string weak)
    {
        var email = await CreateAccountAsync(AccountRole.Employee);
        var token = await RequestLinkAsync(email);

        var rejected = await ResetAsync(email, token, weak);

        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        var problem = await rejected.Content.ReadAsStringAsync();
        Assert.DoesNotContain("invalid or expired", problem, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("assword", problem);
        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(email, token, NewPassword)).StatusCode);
    }

    [Theory]
    [InlineData("{\"email\":\"{0}\",\"token\":\"{1}\"}")]
    [InlineData("{\"email\":\"{0}\",\"token\":\"{1}\",\"newPassword\":null}")]
    [InlineData("{\"email\":\"{0}\",\"token\":\"{1}\",\"newPassword\":\"\"}")]
    public async Task A_missing_new_password_is_rejected_with_a_400_and_the_link_still_works(string template)
    {
        var email = await CreateAccountAsync(AccountRole.Employee);
        var token = await RequestLinkAsync(email);
        var body = new StringContent(template.Replace("{0}", email).Replace("{1}", token), Encoding.UTF8, "application/json");

        var response = await _api.CreateClient().PostAsync("/auth/reset-password", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(email, token, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task A_missing_field_is_rejected_as_an_invalid_link()
    {
        var email = await CreateAccountAsync(AccountRole.Employee);

        await AssertInvalidLinkAsync(await ResetAsync(email, "", NewPassword));
        await AssertInvalidLinkAsync(await ResetAsync("", "abc", NewPassword));
    }

    [Fact]
    public async Task Resetting_lifts_the_temporary_lock_and_forgets_the_failed_attempts()
    {
        var email = await CreateAccountAsync(AccountRole.Employee);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await LoginAsync(email, "Wrong-Horse-1");
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, Password)).StatusCode);
        var token = await RequestLinkAsync(email);

        await ResetAsync(email, token, NewPassword);

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, NewPassword)).StatusCode);
        Assert.Equal(0, await ScalarAsync<int>($"SELECT access_failed_count FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'"));
    }

    [Fact]
    public async Task Resetting_ends_the_obligation_to_change_an_initial_password()
    {
        var email = await CreateAccountAsync(AccountRole.CompanyAdmin, mustChangePassword: true);
        var token = await RequestLinkAsync(email);

        await ResetAsync(email, token, NewPassword);

        var client = await SignedInAsync(email, NewPassword);
        Assert.False((await client.GetFromJsonAsync<CurrentAccountResponse>("/auth/me"))!.MustChangePassword);
    }

    [Fact]
    public async Task Sessions_from_before_the_reset_stop_working()
    {
        var email = await CreateAccountAsync(AccountRole.Employee);
        var old = await SignedInAsync(email, Password);
        var token = await RequestLinkAsync(email);

        await ResetAsync(email, token, NewPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, (await old.GetAsync("/auth/me")).StatusCode);
    }

    [Fact]
    public async Task The_platform_admin_can_reset_too()
    {
        var email = await CreateAccountAsync(AccountRole.PlatformAdmin);
        var token = await RequestLinkAsync(email);

        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(email, token, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, NewPassword)).StatusCode);
    }

    // ---- Helpers

    private async Task AssertInvalidLinkAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("invalid or expired", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    private Task<HttpResponseMessage> ResetAsync(string email, string token, string password) =>
        _api.CreateClient().PostAsJsonAsync("/auth/reset-password", new ResetPasswordRequest(email, token, password));

    private async Task<string> RequestLinkAsync(string email)
    {
        var before = _mail.Sent.Count;
        await _api.CreateClient().PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest(email));

        return TokenOf(_mail.Sent[before]);
    }

    private static string TokenOf(OutgoingMail mail)
    {
        var line = mail.Body.Split('\n').Select(text => text.Trim()).Single(text => text.StartsWith("https://", StringComparison.Ordinal));

        return System.Web.HttpUtility.ParseQueryString(new Uri(line).Query)["token"]!;
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        _api.CreateClient().PostAsJsonAsync("/auth/login", new LoginRequest(email, password));

    private async Task<HttpClient> SignedInAsync(string email, string password)
    {
        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private async Task<string> CreateAccountAsync(AccountRole role, bool mustChangePassword = false)
    {
        Company? company = null;
        if (role.BelongsToCompany())
        {
            company = Company.Create($"reset-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
            await using var context = database.CreateAppContext(company.Id);
            context.Add(company);
            await context.SaveChangesAsync();
        }

        var email = $"user-{Guid.NewGuid():N}@example.com";
        using var scope = _api.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = company?.Id;
        var created = await scope.ServiceProvider.GetRequiredService<UserManager<Account>>()
            .CreateAsync(Account.Create(email, role, company?.Id, mustChangePassword), Password);
        Assert.True(created.Succeeded);

        return email;
    }

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);

        return (T)(await command.ExecuteScalarAsync())!;
    }

    private sealed record TokenResponse(string AccessToken);
}

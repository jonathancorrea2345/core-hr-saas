using System.Net;
using System.Net.Http.Json;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Contracts.Authentication;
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

public sealed class SignInEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 15, 0, 0, TimeSpan.Zero);

    private WebApplicationFactory<Program> _api = null!;

    public Task InitializeAsync()
    {
        _api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task A_company_account_signs_in_with_the_right_password()
    {
        var email = await CreateAccountAsync(AccountRole.CompanyAdmin);

        var response = await LoginAsync(email, Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(string.IsNullOrEmpty((await response.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken));
    }

    [Fact]
    public async Task The_platform_admin_signs_in_without_a_company()
    {
        var email = await CreateAccountAsync(AccountRole.PlatformAdmin);

        var response = await LoginAsync(email, Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_email_is_not_case_sensitive()
    {
        var email = await CreateAccountAsync(AccountRole.Employee);

        var response = await LoginAsync($" {email.ToUpperInvariant()} ", Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_wrong_password_and_an_unknown_account_get_the_same_answer()
    {
        var email = await CreateAccountAsync(AccountRole.Employee);

        var wrongPassword = await LoginAsync(email, "Wrong-Password-1");
        var unknownAccount = await LoginAsync("nobody@example.com", Password);

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownAccount.StatusCode);
        Assert.Equal(await wrongPassword.Content.ReadAsStringAsync(), await unknownAccount.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_suspended_company_gets_the_same_answer_as_a_wrong_password()
    {
        var email = await CreateAccountAsync(AccountRole.CompanyAdmin, suspended: true);
        var wrongPassword = await LoginAsync("nobody@example.com", Password);

        var response = await LoginAsync(email, Password);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(await wrongPassword.Content.ReadAsStringAsync(), await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Five_failed_attempts_lock_the_account_even_for_the_right_password()
    {
        var email = await CreateAccountAsync(AccountRole.Employee);
        var other = await CreateAccountAsync(AccountRole.Employee);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, "Wrong-Password-1")).StatusCode);
        }

        var locked = await LoginAsync(email, Password);
        var unaffected = await LoginAsync(other, Password);

        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.Equal(HttpStatusCode.OK, unaffected.StatusCode);
    }

    [Fact]
    public async Task The_lock_lasts_five_minutes()
    {
        var email = await CreateAccountAsync(AccountRole.Employee);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await LoginAsync(email, "Wrong-Password-1");
        }

        var remaining = await ScalarAsync<decimal>(
            $"SELECT extract(epoch FROM lockout_end - now()) FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'");

        Assert.InRange(remaining, 250m, 300m);
    }

    [Theory]
    [InlineData("", "x")]
    [InlineData("a@example.com", "")]
    public async Task A_request_without_email_or_password_is_a_bad_request(string email, string password)
    {
        var response = await LoginAsync(email, password);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        _api.CreateClient().PostAsJsonAsync("/auth/login", new LoginRequest(email, password));

    private async Task<string> CreateAccountAsync(AccountRole role, bool suspended = false)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";
        Guid? companyId = null;

        if (role.BelongsToCompany())
        {
            var company = Company.Create($"sign-in-{Guid.NewGuid():N}", "Test company", "UTC", "en", Now);
            companyId = company.Id;
            await using var context = database.CreateAppContext(company.Id);
            context.Add(company);
            await context.SaveChangesAsync();

            if (suspended)
            {
                await ExecuteAsync($"UPDATE companies SET status = 'Suspended' WHERE id = '{company.Id}'");
            }
        }

        using var scope = _api.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = companyId;
        var created = await scope.ServiceProvider.GetRequiredService<UserManager<Account>>()
            .CreateAsync(Account.Create(email, role, companyId), Password);
        Assert.True(created.Succeeded, string.Join(", ", created.Errors.Select(e => e.Description)));

        return email;
    }

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private sealed record TokenResponse(string AccessToken);
}

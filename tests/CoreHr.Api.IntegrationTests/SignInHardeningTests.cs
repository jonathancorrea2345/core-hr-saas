using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Contracts.Authentication;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace CoreHr.Api.IntegrationTests;

public sealed class SignInHardeningTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 15, 0, 0, TimeSpan.Zero);

    private readonly CountingHasher _hasher = new();
    private WebApplicationFactory<Program> _api = null!;

    public Task InitializeAsync()
    {
        _api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString)
            .ConfigureTestServices(services =>
            {
                services.RemoveAll<IPasswordHasher<Account>>();
                services.AddSingleton<IPasswordHasher<Account>>(_hasher);
            }));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task Every_rejection_does_the_same_password_work_as_a_wrong_password()
    {
        var wrongPassword = await CreateAccountAsync(AccountRole.Employee);
        var suspended = await CreateAccountAsync(AccountRole.Employee, suspended: true);
        var locked = await CreateAccountAsync(AccountRole.Employee);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await LoginAsync(locked, "Wrong-Password-1");
        }

        var rejections = new[]
        {
            (wrongPassword, "Wrong-Password-1"),
            ("nobody@example.com", Password),
            (suspended, Password),
            (locked, Password),
        };

        foreach (var (email, password) in rejections)
        {
            _hasher.Verifications = 0;

            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, password)).StatusCode);
            Assert.Equal(1, _hasher.Verifications);
        }
    }

    [Fact]
    public async Task Parallel_wrong_attempts_still_lock_the_account()
    {
        var email = await CreateAccountAsync(AccountRole.Employee);

        await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => LoginAsync(email, "Wrong-Password-1")));

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, Password)).StatusCode);
        var locked = await ScalarAsync<bool>(
            $"SELECT lockout_end > now() FROM accounts WHERE normalized_email = '{email.ToUpperInvariant()}'");
        Assert.True(locked);
    }

    [Fact]
    public async Task A_successful_sign_in_clears_the_failed_attempts()
    {
        var email = await CreateAccountAsync(AccountRole.Employee);
        for (var attempt = 0; attempt < 4; attempt++)
        {
            await LoginAsync(email, "Wrong-Password-1");
        }

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, Password)).StatusCode);
        for (var attempt = 0; attempt < 4; attempt++)
        {
            await LoginAsync(email, "Wrong-Password-1");
        }

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, Password)).StatusCode);
    }

    [Fact]
    public async Task A_company_role_without_a_company_in_its_token_is_rejected()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Email, "x@example.com"),
                new Claim(ClaimTypes.Role, nameof(AccountRole.Employee)),
            ],
            BearerTokenDefaults.AuthenticationScheme));
        var options = _api.Services.GetRequiredService<IOptionsMonitor<BearerTokenOptions>>()
            .Get(BearerTokenDefaults.AuthenticationScheme);
        var token = options.BearerTokenProtector.Protect(
            new AuthenticationTicket(
                principal,
                new AuthenticationProperties { ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1) },
                BearerTokenDefaults.AuthenticationScheme));
        var client = _api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        _api.CreateClient().PostAsJsonAsync("/auth/login", new LoginRequest(email, password));

    private async Task<string> CreateAccountAsync(AccountRole role, bool suspended = false)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";
        var company = Company.Create($"hardening-{Guid.NewGuid():N}", "Test company", "UTC", "en", Now);

        await using (var context = database.CreateAppContext(company.Id))
        {
            context.Add(company);
            await context.SaveChangesAsync();
        }

        if (suspended)
        {
            await ExecuteAsync($"UPDATE companies SET status = 'Suspended' WHERE id = '{company.Id}'");
        }

        using var scope = _api.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = company.Id;
        var created = await scope.ServiceProvider.GetRequiredService<UserManager<Account>>()
            .CreateAsync(Account.Create(email, role, company.Id), Password);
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

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private sealed class CountingHasher : IPasswordHasher<Account>
    {
        private readonly PasswordHasher<Account> _inner = new();
        private int _verifications;

        public int Verifications
        {
            get => Volatile.Read(ref _verifications);
            set => Volatile.Write(ref _verifications, value);
        }

        public string HashPassword(Account user, string password) => _inner.HashPassword(user, password);

        public PasswordVerificationResult VerifyHashedPassword(Account user, string hashedPassword, string providedPassword)
        {
            Interlocked.Increment(ref _verifications);
            return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }
}

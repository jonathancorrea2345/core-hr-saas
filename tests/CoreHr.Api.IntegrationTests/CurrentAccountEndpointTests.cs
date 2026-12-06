using System.Net;
using System.Net.Http.Headers;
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

namespace CoreHr.Api.IntegrationTests;

public sealed class CurrentAccountEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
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
    public async Task Without_a_session_the_account_is_rejected()
    {
        var response = await _api.CreateClient().GetAsync("/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_company_account_sees_its_email_role_and_company()
    {
        var (email, companyName) = await CreateAccountAsync(AccountRole.CompanyAdmin);

        var me = await GetMeAsync(email);

        Assert.Equal(new CurrentAccountResponse(email, "CompanyAdmin", companyName), me);
    }

    [Fact]
    public async Task The_platform_admin_has_no_company()
    {
        var (email, _) = await CreateAccountAsync(AccountRole.PlatformAdmin);

        var me = await GetMeAsync(email);

        Assert.Equal(new CurrentAccountResponse(email, "PlatformAdmin", null), me);
    }

    [Fact]
    public async Task The_company_comes_from_the_account_and_never_from_the_request()
    {
        var (email, companyName) = await CreateAccountAsync(AccountRole.Employee);
        var (_, otherCompanyName) = await CreateAccountAsync(AccountRole.Employee);
        var client = await SignedInClientAsync(email);

        var me = await client.GetFromJsonAsync<CurrentAccountResponse>(
            $"/auth/me?tenantId={Guid.NewGuid()}&company={otherCompanyName}");

        Assert.Equal(companyName, me!.CompanyName);
    }

    [Fact]
    public async Task A_forged_token_is_rejected()
    {
        var client = _api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-real-token");

        var response = await client.GetAsync("/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<CurrentAccountResponse?> GetMeAsync(string email) =>
        await (await SignedInClientAsync(email)).GetFromJsonAsync<CurrentAccountResponse>("/auth/me");

    private async Task<HttpClient> SignedInClientAsync(string email)
    {
        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private async Task<(string Email, string CompanyName)> CreateAccountAsync(AccountRole role)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";
        var companyName = $"Company {Guid.NewGuid():N}";
        Guid? companyId = null;

        if (role.BelongsToCompany())
        {
            var company = Company.Create($"me-{Guid.NewGuid():N}", companyName, "UTC", "en", Now);
            companyId = company.Id;
            await using var context = database.CreateAppContext(company.Id);
            context.Add(company);
            await context.SaveChangesAsync();
        }

        using var scope = _api.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = companyId;
        var created = await scope.ServiceProvider.GetRequiredService<UserManager<Account>>()
            .CreateAsync(Account.Create(email, role, companyId), Password);
        Assert.True(created.Succeeded);

        return (email, companyName);
    }

    private sealed record TokenResponse(string AccessToken);
}

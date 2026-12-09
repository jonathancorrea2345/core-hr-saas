using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CoreHr.Api.IntegrationTests.Mail;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Application.Mail;
using CoreHr.Contracts.Authentication;
using CoreHr.Contracts.Employees;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Domain.Employees;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Api.IntegrationTests;

/// <summary>Any account of the company sees the photo of a colleague, and of nobody else.</summary>
public sealed class EmployeePhotoReadTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    private readonly string _key = Guid.NewGuid().ToString("N");
    private int _number;

    private WebApplicationFactory<Program> _api = null!;

    public Task InitializeAsync()
    {
        _api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString)
            .UseSetting("Web:BaseUrl", "https://web.example")
            .ConfigureTestServices(services => services.AddSingleton<IMailSender>(new CapturingMailSender())));

        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Theory]
    [InlineData(AccountRole.CompanyAdmin)]
    [InlineData(AccountRole.Hr)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Employee)]
    public async Task Every_account_of_the_company_gets_the_photo_of_a_colleague_even_without_an_employee(AccountRole role)
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        await KeepPhotoAsync(company, ana.Id, "image/png", Png);
        var client = await SignedInAsync(role, company, null);

        var response = await client.GetAsync($"/employees/{ana.Id}/photo");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Png, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task The_photo_comes_with_its_own_type_nosniff_a_validator_and_a_private_cache()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        await KeepPhotoAsync(company, ana.Id, "image/jpeg", [0xFF, 0xD8, 0xFF, 0xE0, 9]);
        var client = await SignedInAsync(AccountRole.Employee, company, null);

        var response = await client.GetAsync($"/employees/{ana.Id}/photo");

        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.NotNull(response.Headers.ETag);
        Assert.True(response.Headers.CacheControl?.Private);
        Assert.True(response.Headers.CacheControl?.NoCache);
    }

    [Fact]
    public async Task A_photo_that_did_not_change_is_not_sent_again_and_one_that_did_is()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        await KeepPhotoAsync(company, ana.Id, "image/png", Png);
        var client = await SignedInAsync(AccountRole.Employee, company, null);
        var etag = (await client.GetAsync($"/employees/{ana.Id}/photo")).Headers.ETag!;

        var same = await Get(client, ana.Id, etag);
        await KeepPhotoAsync(company, ana.Id, "image/jpeg", [0xFF, 0xD8, 0xFF, 0xE0, 7], Now.AddMinutes(5));
        var changed = await Get(client, ana.Id, etag);

        Assert.Equal(HttpStatusCode.NotModified, same.StatusCode);
        Assert.Empty(await same.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.NotEqual(etag, changed.Headers.ETag);
        Assert.Equal("image/jpeg", changed.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Someone_without_a_photo_has_none_to_get()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, null);

        var response = await client.GetAsync($"/employees/{ana.Id}/photo");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task The_photo_of_another_company_looks_the_same_as_no_photo_at_all()
    {
        var mine = await CompanyAsync();
        var other = await CompanyAsync();
        var cora = await HireAsync(other, "Cora");
        await KeepPhotoAsync(other, cora.Id, "image/png", Png);
        var client = await SignedInAsync(AccountRole.Employee, mine, null);

        var theirs = await client.GetAsync($"/employees/{cora.Id}/photo");
        var nobody = await client.GetAsync($"/employees/{Guid.NewGuid()}/photo");

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (theirs.StatusCode, nobody.StatusCode));
        Assert.Equal(await TitleAsync(nobody), await TitleAsync(theirs));
    }

    [Fact]
    public async Task Whoever_left_the_company_is_not_shown()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        await KeepPhotoAsync(company, ana.Id, "image/png", Png);
        var left = await company.Hr.PostAsJsonAsync(
            $"/employees/{ana.Id}/termination", new TerminationRequest(new DateOnly(2026, 6, 1), "resignation", ana.Version, null));
        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);
        var client = await SignedInAsync(AccountRole.Employee, company, null);

        var response = await client.GetAsync($"/employees/{ana.Id}/photo");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task The_platform_admin_has_no_photos()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        await KeepPhotoAsync(company, ana.Id, "image/png", Png);
        var client = await SignedInAsync(AccountRole.PlatformAdmin, (Company?)null, null);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/employees/{ana.Id}/photo")).StatusCode);
    }

    [Fact]
    public async Task Without_a_session_there_are_no_photos()
    {
        var response = await _api.CreateClient().GetAsync($"/employees/{Guid.NewGuid()}/photo");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Reading_the_photo_does_not_open_the_employee_record_to_the_company()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, null);

        var record = await client.GetAsync($"/employees/{ana.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, record.StatusCode);
    }

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("title").GetString();

    private static Task<HttpResponseMessage> Get(HttpClient client, Guid employeeId, EntityTagHeaderValue etag)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"/employees/{employeeId}/photo");
        request.Headers.IfNoneMatch.Add(etag);

        return client.SendAsync(request);
    }

    private async Task KeepPhotoAsync(Tenant company, Guid employeeId, string contentType, byte[] data, DateTimeOffset? at = null)
    {
        await using var context = database.CreateAppContext(company.Company.Id);
        var existing = await context.EmployeePhotos.FindAsync(employeeId);
        if (existing is null)
        {
            context.EmployeePhotos.Add(EmployeePhoto.Create(company.Company.Id, employeeId, contentType, data, at ?? Now));
        }
        else
        {
            existing.Replace(contentType, data, at ?? Now);
        }

        await context.SaveChangesAsync();
    }

    private async Task<EmployeeResponse> HireAsync(Tenant company, string name)
    {
        var number = Interlocked.Increment(ref _number);
        var request = new EmployeeRequest(
            name, "Perez", company.DocumentTypeId, $"D{number}-{_key[..10]}", $"{name.ToLowerInvariant()}{number}-{_key}@andina.example",
            new DateOnly(2026, 3, 1), company.PositionId, company.DepartmentId, Version: 1);
        var response = await company.Hr.PostAsJsonAsync("/employees", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<EmployeeResponse>())!;
    }

    private async Task<Tenant> CompanyAsync()
    {
        var company = Company.Create($"photo-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
        var department = Department.Create(company.Id, "Sales", Now);
        var position = Position.Create(company.Id, "Analyst", Now);
        var type = IdentityDocumentType.Create(company.Id, "Passport", Now);
        await using (var context = database.CreateAppContext(company.Id))
        {
            context.AddRange(company, department, position, type);
            await context.SaveChangesAsync();
        }

        return new Tenant(company, await SignedInAsync(AccountRole.Hr, company, null), type.Id, position.Id, department.Id);
    }

    private async Task<HttpClient> SignedInAsync(AccountRole role, Tenant company, Guid? employeeId) =>
        await SignedInAsync(role, company.Company, employeeId);

    private async Task<HttpClient> SignedInAsync(AccountRole role, Company? company, Guid? employeeId)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";

        using (var scope = _api.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = company?.Id;
            var account = Account.Create(email, role, company?.Id);
            if (employeeId is { } id)
            {
                account.LinkTo(id);
            }

            var created = await scope.ServiceProvider.GetRequiredService<UserManager<Account>>().CreateAsync(account, Password);
            Assert.True(created.Succeeded);
        }

        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private sealed record Tenant(Company Company, HttpClient Hr, Guid DocumentTypeId, Guid PositionId, Guid DepartmentId);

    private sealed record TokenResponse(string AccessToken);
}

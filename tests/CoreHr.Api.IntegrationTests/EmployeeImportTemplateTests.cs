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
using CoreHr.Infrastructure.Employees;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Api.IntegrationTests;

/// <summary>HR downloads the empty CSV that says which columns an import takes.</summary>
public sealed class EmployeeImportTemplateTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Path = "/employees/import/template";
    private const string Password = "Correct-Horse-9";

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

    [Fact]
    public async Task Hr_downloads_a_csv_with_only_the_headers_in_order()
    {
        var client = await SignedInAsync(AccountRole.Hr);

        var response = await client.GetAsync(Path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet);
        Assert.Equal("employees-template.csv", response.Content.Headers.ContentDisposition?.FileName);
        var content = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(
            "\uFEFFfirst_name,last_name,document_type,document_number,work_email,hire_date,position,department,manager_email,phone,personal_email,address\r\n",
            Encoding.UTF8.GetString(content));
        // The template is read back as a file with the right headers and nothing to import.
        Assert.Equal(EmployeeCsvError.NoRows, EmployeeCsvReader.Read(content).Error);
    }

    [Theory]
    [InlineData(AccountRole.CompanyAdmin)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Employee)]
    [InlineData(AccountRole.PlatformAdmin)]
    public async Task Nobody_but_hr_gets_the_template(AccountRole role)
    {
        var client = await SignedInAsync(role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Path)).StatusCode);
    }

    [Fact]
    public async Task Without_a_session_there_is_no_template()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateClient().GetAsync(Path)).StatusCode);
    }

    private async Task<HttpClient> SignedInAsync(AccountRole role)
    {
        var company = role == AccountRole.PlatformAdmin
            ? null
            : Company.Create($"import-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", DateTimeOffset.UtcNow);
        if (company is not null)
        {
            await using var context = database.CreateAppContext(company.Id);
            context.Add(company);
            await context.SaveChangesAsync();
        }

        var email = $"user-{Guid.NewGuid():N}@example.com";
        using (var scope = _api.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = company?.Id;
            var accounts = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
            Assert.True((await accounts.CreateAsync(Account.Create(email, role, company?.Id), Password)).Succeeded);
        }

        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private sealed record TokenResponse(string AccessToken);
}

using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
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
using Xunit.Abstractions;

namespace CoreHr.Api.IntegrationTests;

/// <summary>Any account of the company sees who works there and under whom, and nothing else about anyone.</summary>
public sealed class OrgChartEndpointTests(DatabaseFixture database, ITestOutputHelper output)
    : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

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

    [Fact]
    public async Task The_chart_lists_who_is_active_with_their_boss_name_and_position_ordered_by_name()
    {
        var company = await CompanyAsync();
        var boss = await HireAsync(company, "Zeta", "Dora");
        var ana = await HireAsync(company, "Alfa", "Ana", boss.WorkEmail);
        var bob = await HireAsync(company, "Alfa", "Bob", ana.WorkEmail);
        var client = await SignedInAsync(AccountRole.Employee, company, null);

        var chart = await client.GetFromJsonAsync<List<OrgChartNodeResponse>>("/org-chart");

        Assert.Equal(
            [
                new OrgChartNodeResponse(ana.Id, boss.Id, "Ana", "Alfa", "Analyst"),
                new OrgChartNodeResponse(bob.Id, ana.Id, "Bob", "Alfa", "Analyst"),
                new OrgChartNodeResponse(boss.Id, null, "Dora", "Zeta", "Analyst"),
            ],
            chart);
    }

    [Fact]
    public async Task Whoever_left_is_not_in_the_chart_and_their_reports_hang_from_the_new_boss()
    {
        var company = await CompanyAsync();
        var top = await HireAsync(company, "Top", "Tina");
        var middle = await HireAsync(company, "Middle", "Mia", top.WorkEmail);
        var leaf = await HireAsync(company, "Leaf", "Leo", middle.WorkEmail);
        var left = await company.Hr.PostAsJsonAsync(
            $"/employees/{middle.Id}/termination",
            new TerminationRequest(new DateOnly(2026, 6, 1), "resignation", middle.Version, top.WorkEmail));
        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);
        var client = await SignedInAsync(AccountRole.Hr, company, null);

        var chart = await client.GetFromJsonAsync<List<OrgChartNodeResponse>>("/org-chart");

        Assert.Equal(new[] { top.Id, leaf.Id }.Order(), chart!.Select(node => node.Id).Order());
        Assert.Equal(top.Id, chart!.Single(node => node.Id == leaf.Id).ManagerId);
    }

    [Fact]
    public async Task Each_node_has_only_five_fields()
    {
        var company = await CompanyAsync();
        await HireAsync(company, "Boss", "Dora", phone: "300 111 2222", personal: "dora.home@example.com", address: "Calle 1");
        var client = await SignedInAsync(AccountRole.Employee, company, null);

        var raw = await client.GetStringAsync("/org-chart");
        using var document = JsonDocument.Parse(raw);
        var fields = document.RootElement[0].EnumerateObject().Select(property => property.Name).Order().ToList();

        Assert.Equal(["firstName", "id", "lastName", "managerId", "positionName"], fields);
        Assert.DoesNotContain("300 111 2222", raw);
        Assert.DoesNotContain("dora.home", raw);
        Assert.DoesNotContain("andina.example", raw);
    }

    [Theory]
    [InlineData(AccountRole.CompanyAdmin)]
    [InlineData(AccountRole.Hr)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Employee)]
    public async Task Every_account_of_the_company_has_the_chart_even_without_an_employee(AccountRole role)
    {
        var company = await CompanyAsync();
        var boss = await HireAsync(company, "Boss", "Dora");
        var client = await SignedInAsync(role, company, null);

        var chart = await client.GetFromJsonAsync<List<OrgChartNodeResponse>>("/org-chart");

        Assert.Equal([boss.Id], chart!.Select(node => node.Id));
    }

    [Fact]
    public async Task Nobody_of_another_company_is_in_the_chart()
    {
        var mine = await CompanyAsync();
        var other = await CompanyAsync();
        var ours = await HireAsync(mine, "Ours", "Oscar");
        await HireAsync(other, "Theirs", "Tomas");
        var client = await SignedInAsync(AccountRole.Employee, mine, null);

        var chart = await client.GetFromJsonAsync<List<OrgChartNodeResponse>>("/org-chart");

        Assert.Equal([ours.Id], chart!.Select(node => node.Id));
    }

    [Fact]
    public async Task The_platform_admin_has_no_chart()
    {
        var client = await SignedInAsync(AccountRole.PlatformAdmin, (Company?)null, null);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/org-chart")).StatusCode);
    }

    [Fact]
    public async Task Without_a_session_there_is_no_chart()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateClient().GetAsync("/org-chart")).StatusCode);
    }

    [Fact]
    public async Task A_chart_of_five_thousand_comes_in_under_two_seconds()
    {
        var company = await CompanyAsync();
        var boss = await HireAsync(company, "Boss", "Dora");

        // Written straight to the database, in three levels: the API is not what is under test while filling it.
        await using (var context = database.CreateAppContext(company.Company.Id))
        {
            var leads = Enumerable.Range(0, 50).Select(index => Employee.Create(
                company.Company.Id,
                new EmployeeDetails($"Lead{index}", "Level", company.DocumentTypeId, $"L-{_key[..8]}-{index}", $"lead{index}-{_key}@andina.example",
                    new DateOnly(2026, 1, 1), company.PositionId, company.DepartmentId, ManagerId: boss.Id),
                Now)).ToList();
            context.Employees.AddRange(leads);
            context.Employees.AddRange(Enumerable.Range(0, 4949).Select(index => Employee.Create(
                company.Company.Id,
                new EmployeeDetails($"Name{index}", "Worker", company.DocumentTypeId, $"W-{_key[..8]}-{index}", $"w{index}-{_key}@andina.example",
                    new DateOnly(2026, 1, 1), company.PositionId, company.DepartmentId, ManagerId: leads[index % leads.Count].Id),
                Now)));
            await context.SaveChangesAsync();
        }

        var client = await SignedInAsync(AccountRole.Employee, company, null);

        // The first request warms up the application, which is not what is measured.
        await client.GetAsync("/org-chart");
        var clock = Stopwatch.StartNew();
        var chart = await client.GetFromJsonAsync<List<OrgChartNodeResponse>>("/org-chart");
        clock.Stop();
        output.WriteLine($"Chart of {chart!.Count} listed in {clock.ElapsedMilliseconds} ms");

        Assert.Equal(5000, chart.Count);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2), $"It took {clock.ElapsedMilliseconds} ms.");
    }

    private async Task<EmployeeResponse> HireAsync(
        Tenant company, string lastName, string firstName, string? managerEmail = null, string? phone = null, string? personal = null, string? address = null)
    {
        var number = Interlocked.Increment(ref _number);
        var request = new EmployeeRequest(
            firstName, lastName, company.DocumentTypeId, $"D{number}-{_key[..10]}", $"p{number}-{_key}@andina.example",
            new DateOnly(2026, 3, 1), company.PositionId, company.DepartmentId, Phone: phone, PersonalEmail: personal, Address: address,
            Version: 1, ManagerEmail: managerEmail);
        var response = await company.Hr.PostAsJsonAsync("/employees", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<EmployeeResponse>())!;
    }

    private async Task<Tenant> CompanyAsync()
    {
        var company = Company.Create($"chart-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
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

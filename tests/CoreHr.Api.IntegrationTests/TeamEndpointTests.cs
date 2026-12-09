using System.Diagnostics;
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
using Npgsql;
using Xunit.Abstractions;

namespace CoreHr.Api.IntegrationTests;

/// <summary>A manager reads the working data of their team, and nothing else about anyone.</summary>
public sealed class TeamEndpointTests(DatabaseFixture database, ITestOutputHelper output)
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
    public async Task The_team_is_the_manager_and_everyone_who_reports_to_them_directly_or_not()
    {
        var company = await CompanyAsync();
        var boss = await HireAsync(company, "Boss", "Dora");
        var mid = await HireAsync(company, "Mid", "Carlos", boss.WorkEmail);
        await HireAsync(company, "Leaf", "Beatriz", mid.WorkEmail);
        await HireAsync(company, "Direct", "Ana", boss.WorkEmail);
        await HireAsync(company, "Outsider", "Zoe");
        var client = await SignedInAsync(AccountRole.Manager, company, boss.Id);

        var team = await client.GetFromJsonAsync<TeamListResponse>("/team");

        Assert.Equal(4, team!.Total);
        Assert.Equal(
            new[] { "Direct Ana", "Boss Dora", "Mid Carlos", "Leaf Beatriz" }.Order(),
            team.Items.Select(member => $"{member.LastName} {member.FirstName}").Order());
        Assert.Equal(
            team.Items.Select(member => member.LastName),
            team.Items.Select(member => member.LastName).OrderBy(name => name, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_member_shows_the_working_data_and_no_personal_data()
    {
        var company = await CompanyAsync();
        var boss = await HireAsync(company, "Boss", "Dora");
        var ana = await HireAsync(company, "Direct", "Ana", boss.WorkEmail, phone: "300 111 2222", personal: "ana.personal@example.com", address: "Calle 1");
        var client = await SignedInAsync(AccountRole.Manager, company, boss.Id);

        var response = await client.GetAsync($"/team/{ana.Id}");
        var json = await response.Content.ReadAsStringAsync();
        var member = System.Text.Json.JsonSerializer.Deserialize<TeamMemberResponse>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            ("Ana", "Direct", ana.WorkEmail, "Analyst", "Sales", "Dora Boss", new DateOnly(2026, 3, 1)),
            (member!.FirstName, member.LastName, member.WorkEmail, member.PositionName, member.DepartmentName, member.ManagerName, member.HireDate));
        foreach (var hidden in new[] { "300 111 2222", "ana.personal@example.com", "Calle 1", "documentNumber", "documentTypeId", "phone", "personalEmail", "address" })
        {
            Assert.DoesNotContain(hidden, json, StringComparison.OrdinalIgnoreCase);
        }

        var list = await client.GetStringAsync("/team");
        foreach (var hidden in new[] { "300 111 2222", "ana.personal@example.com", "Calle 1", "documentNumber" })
        {
            Assert.DoesNotContain(hidden, list, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Someone_outside_the_team_is_as_unknown_as_one_that_does_not_exist()
    {
        var company = await CompanyAsync();
        var other = await CompanyAsync();
        var boss = await HireAsync(company, "Boss", "Dora");
        var peer = await HireAsync(company, "Peer", "Pablo");
        var foreign = await HireAsync(other, "Foreign", "Fer");
        var client = await SignedInAsync(AccountRole.Manager, company, boss.Id);

        var statuses = new[]
        {
            (await client.GetAsync($"/team/{peer.Id}")).StatusCode,
            (await client.GetAsync($"/team/{foreign.Id}")).StatusCode,
            (await client.GetAsync($"/team/{Guid.NewGuid()}")).StatusCode,
        };

        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound], statuses);
    }

    [Fact]
    public async Task Whoever_leaves_stops_appearing_in_the_team()
    {
        var company = await CompanyAsync();
        var boss = await HireAsync(company, "Boss", "Dora");
        var ana = await HireAsync(company, "Direct", "Ana", boss.WorkEmail);
        var client = await SignedInAsync(AccountRole.Manager, company, boss.Id);
        var left = await company.Hr.PostAsJsonAsync(
            $"/employees/{ana.Id}/termination", new TerminationRequest(new DateOnly(2026, 6, 1), "resignation", ana.Version, boss.WorkEmail));
        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);

        var team = await client.GetFromJsonAsync<TeamListResponse>("/team");

        Assert.Equal(["Boss"], team!.Items.Select(member => member.LastName));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/team/{ana.Id}")).StatusCode);
    }

    [Fact]
    public async Task A_manager_who_left_the_company_has_no_team()
    {
        var company = await CompanyAsync();
        var boss = await HireAsync(company, "Boss", "Dora");
        var client = await SignedInAsync(AccountRole.Manager, company, boss.Id);
        var left = await company.Hr.PostAsJsonAsync(
            $"/employees/{boss.Id}/termination", new TerminationRequest(new DateOnly(2026, 6, 1), "resignation", boss.Version));
        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);

        var team = await client.GetFromJsonAsync<TeamListResponse>("/team");

        Assert.Equal(0, team!.Total);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/team/{boss.Id}")).StatusCode);
    }

    [Fact]
    public async Task A_reporting_loop_that_got_into_the_data_does_not_hang_the_team()
    {
        var company = await CompanyAsync();
        var boss = await HireAsync(company, "Boss", "Dora");
        var ana = await HireAsync(company, "Direct", "Ana", boss.WorkEmail);
        var client = await SignedInAsync(AccountRole.Manager, company, boss.Id);

        // The API refuses loops, so only a fault in the data could make one: the boss reporting to their own report.
        await using (var admin = new NpgsqlConnection(database.AdminConnectionString))
        {
            await admin.OpenAsync();
            await using var loop = new NpgsqlCommand("UPDATE employees SET manager_id = @ana WHERE id = @boss", admin);
            loop.Parameters.AddWithValue("ana", ana.Id);
            loop.Parameters.AddWithValue("boss", boss.Id);
            await loop.ExecuteNonQueryAsync();
        }

        var team = await client.GetFromJsonAsync<TeamListResponse>("/team");

        Assert.Equal(2, team!.Total);
    }

    [Fact]
    public async Task A_manager_without_an_employee_sees_nobody()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Direct", "Ana");
        var client = await SignedInAsync(AccountRole.Manager, company, null);

        var team = await client.GetFromJsonAsync<TeamListResponse>("/team");

        Assert.Equal((0, 0), (team!.Total, team.Items.Count));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/team/{ana.Id}")).StatusCode);
    }

    [Fact]
    public async Task The_team_comes_in_pages_of_twenty()
    {
        var company = await CompanyAsync();
        var boss = await HireAsync(company, "Boss", "Dora");
        for (var index = 0; index < 24; index++)
        {
            await HireAsync(company, $"Member{index:00}", "Pedro", boss.WorkEmail);
        }

        var client = await SignedInAsync(AccountRole.Manager, company, boss.Id);

        var first = await client.GetFromJsonAsync<TeamListResponse>("/team");
        var second = await client.GetFromJsonAsync<TeamListResponse>("/team?page=2");

        Assert.Equal((25, 20, 5, 2), (first!.Total, first.Items.Count, second!.Items.Count, second.Page));
    }

    [Fact]
    public async Task A_manager_cannot_administer_employees()
    {
        var company = await CompanyAsync();
        var boss = await HireAsync(company, "Boss", "Dora");
        var ana = await HireAsync(company, "Direct", "Ana", boss.WorkEmail);
        var client = await SignedInAsync(AccountRole.Manager, company, boss.Id);

        var answers = new[]
        {
            await client.GetAsync("/employees"),
            await client.GetAsync($"/employees/{ana.Id}"),
            await client.GetAsync($"/employees/{ana.Id}/history"),
            await client.PostAsJsonAsync("/employees", NewEmployee(company, "x", "y", null)),
            await client.PutAsJsonAsync($"/employees/{ana.Id}", NewEmployee(company, "x", "y", null) with { Version = ana.Version }),
            await client.PostAsJsonAsync($"/employees/{ana.Id}/termination", new TerminationRequest(new DateOnly(2026, 6, 1), "other", ana.Version)),
            await client.PostAsJsonAsync($"/employees/{ana.Id}/rehire", new RehireRequest(new DateOnly(2026, 6, 1), company.PositionId, company.DepartmentId, null, ana.Version)),
        };

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode));
        Assert.Equal(ana.Version, (await company.Hr.GetFromJsonAsync<EmployeeResponse>($"/employees/{ana.Id}"))!.Version);
    }

    [Theory]
    [InlineData(AccountRole.Hr)]
    [InlineData(AccountRole.Employee)]
    [InlineData(AccountRole.CompanyAdmin)]
    [InlineData(AccountRole.PlatformAdmin)]
    public async Task Only_a_manager_has_a_team(AccountRole role)
    {
        var company = await CompanyAsync();
        var boss = await HireAsync(company, "Boss", "Dora");
        var client = await SignedInAsync(role, role == AccountRole.PlatformAdmin ? null : company, role == AccountRole.PlatformAdmin ? null : boss.Id);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/team")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/team/{boss.Id}")).StatusCode);
    }

    [Fact]
    public async Task Without_a_session_there_is_no_team()
    {
        var response = await _api.CreateClient().GetAsync("/team");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_team_of_five_thousand_is_listed_in_under_two_seconds()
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
            context.Employees.AddRange(Enumerable.Range(0, 4950).Select(index => Employee.Create(
                company.Company.Id,
                new EmployeeDetails($"Name{index}", "Worker", company.DocumentTypeId, $"W-{_key[..8]}-{index}", $"w{index}-{_key}@andina.example",
                    new DateOnly(2026, 1, 1), company.PositionId, company.DepartmentId, ManagerId: leads[index % leads.Count].Id),
                Now)));
            await context.SaveChangesAsync();
        }

        var client = await SignedInAsync(AccountRole.Manager, company, boss.Id);

        // The first request warms up the application, which is not what is measured.
        await client.GetAsync("/team");
        var clock = Stopwatch.StartNew();
        var team = await client.GetFromJsonAsync<TeamListResponse>("/team?page=200");
        clock.Stop();
        output.WriteLine($"Team of 5001 listed in {clock.ElapsedMilliseconds} ms");

        Assert.Equal((5001, 20), (team!.Total, team.Items.Count));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2), $"It took {clock.ElapsedMilliseconds} ms.");
    }

    private async Task<EmployeeResponse> HireAsync(
        Tenant company, string lastName, string firstName, string? managerEmail = null, string? phone = null, string? personal = null, string? address = null)
    {
        var request = NewEmployee(company, firstName, lastName, managerEmail) with { Phone = phone, PersonalEmail = personal, Address = address };
        var response = await company.Hr.PostAsJsonAsync("/employees", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<EmployeeResponse>())!;
    }

    private EmployeeRequest NewEmployee(Tenant company, string firstName, string lastName, string? managerEmail)
    {
        var number = Interlocked.Increment(ref _number);

        return new(
            firstName, lastName, company.DocumentTypeId, $"D{number}-{_key[..10]}", $"p{number}-{_key}@andina.example",
            new DateOnly(2026, 3, 1), company.PositionId, company.DepartmentId, Version: 1, ManagerEmail: managerEmail);
    }

    private async Task<Tenant> CompanyAsync()
    {
        var company = Company.Create($"team-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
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

    // The account is tied to its employee as an invitation would have done.
    private async Task<HttpClient> SignedInAsync(AccountRole role, Tenant? company, Guid? employeeId) =>
        await SignedInAsync(role, company?.Company, employeeId);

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

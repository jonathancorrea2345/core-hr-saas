using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CoreHr.Api.IntegrationTests.Mail;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Application.Mail;
using CoreHr.Contracts.Authentication;
using CoreHr.Contracts.Employees;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Auditing;
using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Api.IntegrationTests;

/// <summary>An employee reads their own record and changes only their contact data.</summary>
public sealed class OwnProfileEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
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
    public async Task The_employee_reads_their_own_record_with_all_its_data()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana", phone: "300 111 2222", personal: "ana.home@example.com", address: "Calle 1");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);

        var own = await client.GetFromJsonAsync<EmployeeResponse>("/me");

        Assert.Equal(
            (ana.Id, "Ana", ana.DocumentNumber, ana.WorkEmail, "300 111 2222", "ana.home@example.com", "Calle 1", ana.Version),
            (own!.Id, own.FirstName, own.DocumentNumber, own.WorkEmail, own.Phone, own.PersonalEmail, own.Address, own.Version));
    }

    [Fact]
    public async Task Changing_the_contact_saves_it_and_raises_the_version()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana", phone: "300 111 2222");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);

        var response = await client.PutAsJsonAsync("/me", new ContactRequest("300 999 0000", "ana.new@example.com", "Calle 2", ana.Version));
        var own = await client.GetFromJsonAsync<EmployeeResponse>("/me");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(("300 999 0000", "ana.new@example.com", "Calle 2", ana.Version + 1), (own!.Phone, own.PersonalEmail, own.Address, own.Version));
    }

    [Fact]
    public async Task Anything_else_in_the_request_is_ignored()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);

        var response = await client.PutAsJsonAsync("/me", new
        {
            phone = "300 999 0000",
            version = ana.Version,
            firstName = "Mallory",
            lastName = "Changed",
            documentNumber = "HACKED",
            workEmail = "hacked@andina.example",
            hireDate = "2020-01-01",
            positionId = Guid.NewGuid(),
            departmentId = Guid.NewGuid(),
            managerEmail = "boss@andina.example",
            id = Guid.NewGuid(),
        });
        var own = await company.Hr.GetFromJsonAsync<EmployeeResponse>($"/employees/{ana.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(
            ("Ana", ana.LastName, ana.DocumentNumber, ana.WorkEmail, ana.HireDate, ana.PositionId, ana.DepartmentId, "300 999 0000"),
            (own!.FirstName, own.LastName, own.DocumentNumber, own.WorkEmail, own.HireDate, own.PositionId, own.DepartmentId, own.Phone));
    }

    [Fact]
    public async Task The_same_contact_changes_nothing()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana", phone: "300 111 2222");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);

        var response = await client.PutAsJsonAsync("/me", new ContactRequest("300 111 2222", null, null, ana.Version));
        var own = await client.GetFromJsonAsync<EmployeeResponse>("/me");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(ana.Version, own!.Version);
        Assert.DoesNotContain(await EntriesAsync(company), entry => entry.Action == AuditEntry.EmployeeEdited);
    }

    [Fact]
    public async Task A_version_that_is_not_the_current_one_is_a_conflict_that_saves_nothing()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana", phone: "300 111 2222");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);
        await company.Hr.PutAsJsonAsync($"/employees/{ana.Id}", NewEmployee(company, "Ana") with { Version = ana.Version, WorkEmail = ana.WorkEmail, DocumentNumber = ana.DocumentNumber, LastName = "Changed", Phone = "300 111 2222" });

        var response = await client.PutAsJsonAsync("/me", new ContactRequest("300 999 0000", null, null, ana.Version));
        var own = await client.GetFromJsonAsync<EmployeeResponse>("/me");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(EmployeeProblem.StaleTitle, (await response.Content.ReadFromJsonAsync<ProblemDetails>())?.Title);
        Assert.Equal("300 111 2222", own!.Phone);
    }

    [Fact]
    public async Task A_request_without_version_is_refused()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);

        var response = await client.PutAsJsonAsync("/me", new ContactRequest("300 999 0000", null, null, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("version", (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys);
    }

    [Fact]
    public async Task An_invalid_contact_is_named_and_saves_and_records_nothing()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana", phone: "300 111 2222");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);

        var response = await client.PutAsJsonAsync("/me", new ContactRequest("300 999 0000", "not-an-email", null, ana.Version));
        var own = await client.GetFromJsonAsync<EmployeeResponse>("/me");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["personal_email"], (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys);
        Assert.Equal(("300 111 2222", ana.Version), (own!.Phone, own.Version));
        Assert.DoesNotContain(await EntriesAsync(company), entry => entry.Action == AuditEntry.EmployeeEdited);
    }

    [Fact]
    public async Task Whoever_left_cannot_change_their_contact()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana", phone: "300 111 2222");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);
        await company.Hr.PostAsJsonAsync($"/employees/{ana.Id}/termination", new TerminationRequest(new DateOnly(2026, 6, 1), "resignation", ana.Version));

        var response = await client.PutAsJsonAsync("/me", new ContactRequest("300 999 0000", null, null, ana.Version + 1));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(EmployeeProblem.TerminatedTitle, (await response.Content.ReadFromJsonAsync<ProblemDetails>())?.Title);
        Assert.Equal("300 111 2222", (await company.Hr.GetFromJsonAsync<EmployeeResponse>($"/employees/{ana.Id}"))!.Phone);
    }

    [Fact]
    public async Task The_change_is_recorded_with_who_made_it_and_the_fields_but_not_their_values()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana", phone: "300 111 2222");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);

        await client.PutAsJsonAsync("/me", new ContactRequest("300 999 0000", null, "Calle 2", ana.Version));
        var entries = (await EntriesAsync(company)).Where(entry => entry.Action == AuditEntry.EmployeeEdited).ToList();

        Assert.Equal(["address", "phone"], entries.Select(entry => entry.Field).Order());
        Assert.All(entries, entry =>
        {
            Assert.Equal(ana.Id, entry.SubjectId);
            Assert.NotEqual(Guid.Empty, entry.AccountId);
            Assert.Null(entry.OldValue);
            Assert.Null(entry.NewValue);
        });
    }

    [Fact]
    public async Task Two_changes_made_from_one_version_have_one_winner()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);

        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(index =>
            client.PutAsJsonAsync("/me", new ContactRequest($"300 000 000{index}", null, null, ana.Version))));

        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Conflict], responses.Select(response => response.StatusCode).Order());
    }

    [Fact]
    public async Task An_account_without_an_employee_has_no_record()
    {
        var company = await CompanyAsync();
        var client = await SignedInAsync(AccountRole.Employee, company, null);

        var read = await client.GetAsync("/me");
        var write = await client.PutAsJsonAsync("/me", new ContactRequest("300", null, null, 1));

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (read.StatusCode, write.StatusCode));
    }

    [Fact]
    public async Task An_employee_reaches_nobody_else_and_none_of_the_other_screens()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var bob = await HireAsync(company, "Bob");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);

        var answers = new[]
        {
            await client.GetAsync("/employees"),
            await client.GetAsync($"/employees/{bob.Id}"),
            await client.GetAsync($"/employees/{ana.Id}/history"),
            await client.PutAsJsonAsync($"/employees/{ana.Id}", NewEmployee(company, "Ana") with { Version = ana.Version }),
            await client.GetAsync("/team"),
            await client.GetAsync($"/team/{ana.Id}"),
        };

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode));
    }

    [Theory]
    [InlineData(AccountRole.Hr)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.CompanyAdmin)]
    [InlineData(AccountRole.PlatformAdmin)]
    public async Task Only_an_employee_has_this_profile(AccountRole role)
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(role, role == AccountRole.PlatformAdmin ? null : company.Company, role == AccountRole.PlatformAdmin ? null : ana.Id);

        var read = await client.GetAsync("/me");
        var write = await client.PutAsJsonAsync("/me", new ContactRequest("300", null, null, ana.Version));

        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (read.StatusCode, write.StatusCode));
    }

    [Fact]
    public async Task Without_a_session_there_is_no_profile()
    {
        var response = await _api.CreateClient().GetAsync("/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<List<AuditEntry>> EntriesAsync(Tenant company)
    {
        await using var context = database.CreateAppContext(company.Company.Id);

        return await context.AuditEntries.ToListAsync();
    }

    private async Task<EmployeeResponse> HireAsync(Tenant company, string name, string? phone = null, string? personal = null, string? address = null)
    {
        var response = await company.Hr.PostAsJsonAsync("/employees", NewEmployee(company, name) with { Phone = phone, PersonalEmail = personal, Address = address });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<EmployeeResponse>())!;
    }

    private EmployeeRequest NewEmployee(Tenant company, string name)
    {
        var number = Interlocked.Increment(ref _number);

        return new(
            name, "Perez", company.DocumentTypeId, $"D{number}-{_key[..10]}", $"{name.ToLowerInvariant()}{number}-{_key}@andina.example",
            new DateOnly(2026, 3, 1), company.PositionId, company.DepartmentId, Version: 1);
    }

    private async Task<Tenant> CompanyAsync()
    {
        var company = Company.Create($"me-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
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

    // The account is tied to its employee as an invitation would have done.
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

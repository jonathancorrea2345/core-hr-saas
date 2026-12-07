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
using CoreHr.Domain.Employees;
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

/// <summary>HR registers, reads and edits the employees of its company.</summary>
public sealed class EmployeeEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Path = "/employees";
    private const string Password = "Correct-Horse-9";
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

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

    // ---- Create and read

    [Fact]
    public async Task HR_creates_an_employee_and_reads_it_back()
    {
        var hr = await HrAsync();

        var response = await hr.Client.PostAsJsonAsync(Path, hr.NewEmployee() with { FirstName = "  Ana ", Phone = " " });
        var created = await response.Content.ReadFromJsonAsync<EmployeeResponse>();
        var read = await hr.Client.GetFromJsonAsync<EmployeeResponse>($"{Path}/{created!.Id}");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"{Path}/{created.Id}", response.Headers.Location!.OriginalString);
        Assert.Equal(created, read);
        Assert.Equal(("Ana", "Restrepo", "AB-123", "ana@andina.example"), (read!.FirstName, read.LastName, read.DocumentNumber, read.WorkEmail));
        Assert.Equal(new DateOnly(2026, 3, 1), read.HireDate);
        Assert.Equal((hr.DocumentTypeId, hr.PositionId, hr.DepartmentId), (read.DocumentTypeId, read.PositionId, read.DepartmentId));
        Assert.Null(read.Phone);
    }

    [Fact]
    public async Task Every_missing_or_invalid_field_is_named_and_nothing_is_created()
    {
        var hr = await HrAsync();
        var request = hr.NewEmployee() with { FirstName = " ", WorkEmail = "nope", HireDate = null, PositionId = null };

        var response = await hr.Client.PostAsJsonAsync(Path, request);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(EmployeeProblem.InvalidTitle, problem!.Title);
        Assert.Equal(
            [EmployeeFields.FirstName, EmployeeFields.HireDate, EmployeeFields.Position, EmployeeFields.WorkEmail],
            problem.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(0, await CountAsync(hr.Company));
    }

    [Fact]
    public async Task A_reference_of_another_company_is_answered_like_one_that_does_not_exist()
    {
        var hr = await HrAsync();
        var other = await HrAsync();

        var foreign = await hr.Client.PostAsJsonAsync(Path, hr.NewEmployee() with { PositionId = other.PositionId });
        var missing = await hr.Client.PostAsJsonAsync(Path, hr.NewEmployee() with { PositionId = Guid.NewGuid() });
        var foreignMessage = (await foreign.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors[EmployeeFields.Position];
        var missingMessage = (await missing.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors[EmployeeFields.Position];
        var all =await hr.Client.PostAsJsonAsync(Path, hr.NewEmployee() with
        {
            DocumentTypeId = other.DocumentTypeId,
            PositionId = other.PositionId,
            DepartmentId = other.DepartmentId,
        });
        var problem = await all.Content.ReadFromJsonAsync<ValidationProblemDetails>();

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.BadRequest), (foreign.StatusCode, missing.StatusCode));
        Assert.Equal(missingMessage, foreignMessage);
        Assert.Equal(
            [EmployeeFields.Department, EmployeeFields.DocumentType, EmployeeFields.Position],
            problem!.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(0, await CountAsync(hr.Company));
    }

    // ---- Unique document and work email

    [Fact]
    public async Task A_repeated_document_or_work_email_is_a_conflict_that_says_which()
    {
        var hr = await HrAsync();
        await CreateAsync(hr, hr.NewEmployee());
        var second = await CreateAsync(hr, hr.NewEmployee() with { DocumentNumber = "CD-9", WorkEmail = "bea@andina.example" });

        var document = await hr.Client.PostAsJsonAsync(Path, hr.NewEmployee() with { DocumentNumber = " ab-123 ", WorkEmail = "x@andina.example" });
        var email = await hr.Client.PutAsJsonAsync(
            $"{Path}/{second.Id}", hr.NewEmployee() with { DocumentNumber = "CD-9", WorkEmail = "ANA@andina.example" });

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict), (document.StatusCode, email.StatusCode));
        Assert.Equal(EmployeeProblem.DuplicateDocumentTitle, await TitleAsync(document));
        Assert.Equal(EmployeeProblem.DuplicateWorkEmailTitle, await TitleAsync(email));
        Assert.Equal(2, await CountAsync(hr.Company));
        Assert.Equal("bea@andina.example", (await hr.Client.GetFromJsonAsync<EmployeeResponse>($"{Path}/{second.Id}"))!.WorkEmail);
    }

    [Fact]
    public async Task Simultaneous_registrations_of_one_document_create_a_single_employee()
    {
        var hr = await HrAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(index =>
            hr.Client.PostAsJsonAsync(Path, hr.NewEmployee() with { WorkEmail = $"a{index}@andina.example" })));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Equal(5, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, await CountAsync(hr.Company));
    }

    // ---- Edit

    [Fact]
    public async Task HR_edits_an_employee()
    {
        var hr = await HrAsync();
        var created = await CreateAsync(hr, hr.NewEmployee());

        var response = await hr.Client.PutAsJsonAsync(
            $"{Path}/{created.Id}", hr.NewEmployee() with { LastName = "Gil", PositionId = hr.OtherPositionId, Address = "Calle 9" });
        var read = await hr.Client.GetFromJsonAsync<EmployeeResponse>($"{Path}/{created.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(("Gil", hr.OtherPositionId, "Calle 9"), (read!.LastName, read.PositionId, read.Address));
    }

    [Fact]
    public async Task An_employee_of_another_company_is_as_missing_as_one_that_does_not_exist()
    {
        var hr = await HrAsync();
        var other = await HrAsync();
        var foreign = await CreateAsync(other, other.NewEmployee());

        foreach (var id in new[] { foreign.Id, Guid.NewGuid() })
        {
            var read = await hr.Client.GetAsync($"{Path}/{id}");
            var edited = await hr.Client.PutAsJsonAsync($"{Path}/{id}", hr.NewEmployee() with { LastName = "Stolen" });

            Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (read.StatusCode, edited.StatusCode));
            Assert.Equal(EmployeeProblem.NotFoundTitle, await TitleAsync(edited));
        }

        Assert.Equal("Restrepo", (await other.Client.GetFromJsonAsync<EmployeeResponse>($"{Path}/{foreign.Id}"))!.LastName);
    }

    // ---- Audit

    [Fact]
    public async Task Creating_and_editing_are_recorded_without_any_personal_value()
    {
        var hr = await HrAsync();
        var created = await CreateAsync(hr, hr.NewEmployee() with { Phone = "300 111", Address = "Calle 1" });

        await hr.Client.PutAsJsonAsync($"{Path}/{created.Id}", hr.NewEmployee() with
        {
            LastName = "Gil",
            Phone = "300 222",
            Address = "Calle 1",
            PositionId = hr.OtherPositionId,
        });

        var entries = await EntriesAsync(hr.Company);
        Assert.All(entries, entry => Assert.Equal(created.Id, entry.SubjectId));
        Assert.Equal(10, entries.Count(entry => entry.Action == AuditEntry.EmployeeCreated));
        var edits = entries.Where(entry => entry.Action == AuditEntry.EmployeeEdited)
            .Select(entry => (entry.Field!, entry.OldValue, entry.NewValue))
            .OrderBy(entry => entry.Item1, StringComparer.Ordinal);
        Assert.Equal(
            [
                (EmployeeFields.LastName, null, null),
                (EmployeeFields.Phone, null, null),
                (EmployeeFields.Position, hr.PositionId.ToString(), hr.OtherPositionId.ToString()),
            ],
            edits);
        // Only these three fields ever carry a value, in the creation too.
        Assert.Equal(
            [EmployeeFields.Department, EmployeeFields.HireDate, EmployeeFields.Position],
            entries.Where(entry => entry.OldValue is not null || entry.NewValue is not null)
                .Select(entry => entry.Field!)
                .Distinct()
                .Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Nothing_is_recorded_when_nothing_changes_or_the_request_is_rejected()
    {
        var hr = await HrAsync();
        var created = await CreateAsync(hr, hr.NewEmployee());
        var recorded = (await EntriesAsync(hr.Company)).Count;

        var same = await hr.Client.PutAsJsonAsync($"{Path}/{created.Id}", hr.NewEmployee());
        await hr.Client.PutAsJsonAsync($"{Path}/{created.Id}", hr.NewEmployee() with { WorkEmail = "nope" });
        await hr.Client.PostAsJsonAsync(Path, hr.NewEmployee());

        Assert.Equal(HttpStatusCode.NoContent, same.StatusCode);
        Assert.Equal(recorded, (await EntriesAsync(hr.Company)).Count);
    }

    // ---- Roles

    [Theory]
    [InlineData(AccountRole.CompanyAdmin)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Employee)]
    [InlineData(AccountRole.PlatformAdmin)]
    public async Task Only_hr_reaches_employees(AccountRole role)
    {
        var company = role == AccountRole.PlatformAdmin ? null : await CreateCompanyAsync();
        var client = await SignedInAsync(role, company);
        var request = new EmployeeRequest("Ana", "Gil", Guid.NewGuid(), "1", "a@b.example", new DateOnly(2026, 1, 1), Guid.NewGuid(), Guid.NewGuid());

        var created = await client.PostAsJsonAsync(Path, request);
        var read = await client.GetAsync($"{Path}/{Guid.NewGuid()}");
        var edited = await client.PutAsJsonAsync($"{Path}/{Guid.NewGuid()}", request);

        Assert.All([created, read, edited], response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));
    }

    [Fact]
    public async Task Without_a_session_nothing_is_offered() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateClient().GetAsync($"{Path}/{Guid.NewGuid()}")).StatusCode);

    private static async Task<EmployeeResponse> CreateAsync(Hr hr, EmployeeRequest request)
    {
        var response = await hr.Client.PostAsJsonAsync(Path, request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<EmployeeResponse>())!;
    }

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ProblemDetails>())?.Title;

    private async Task<int> CountAsync(Company company)
    {
        await using var context = database.CreateAppContext(company.Id);

        return await context.Employees.CountAsync();
    }

    private async Task<List<AuditEntry>> EntriesAsync(Company company)
    {
        await using var context = database.CreateAppContext(company.Id);

        return await context.AuditEntries.ToListAsync();
    }

    private async Task<Hr> HrAsync()
    {
        var company = await CreateCompanyAsync();
        var department = Department.Create(company.Id, "Sales", Now);
        var position = Position.Create(company.Id, "Analyst", Now);
        var other = Position.Create(company.Id, "Seller", Now);
        var type = IdentityDocumentType.Create(company.Id, "Passport", Now);
        await using (var context = database.CreateAppContext(company.Id))
        {
            context.AddRange(department, position, other, type);
            await context.SaveChangesAsync();
        }

        return new Hr(await SignedInAsync(AccountRole.Hr, company), company, type.Id, position.Id, other.Id, department.Id);
    }

    private async Task<Company> CreateCompanyAsync()
    {
        var company = Company.Create($"employee-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
        await using var context = database.CreateAppContext(company.Id);
        context.Add(company);
        await context.SaveChangesAsync();

        return company;
    }

    private async Task<HttpClient> SignedInAsync(AccountRole role, Company? company)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";

        using (var scope = _api.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = company?.Id;
            var created = await scope.ServiceProvider.GetRequiredService<UserManager<Account>>()
                .CreateAsync(Account.Create(email, role, company?.Id), Password);
            Assert.True(created.Succeeded);
        }

        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private sealed record Hr(
        HttpClient Client, Company Company, Guid DocumentTypeId, Guid PositionId, Guid OtherPositionId, Guid DepartmentId)
    {
        public EmployeeRequest NewEmployee() => new(
            "Ana", "Restrepo", DocumentTypeId, "AB-123", "ana@andina.example", new DateOnly(2026, 3, 1), PositionId, DepartmentId);
    }

    private sealed record TokenResponse(string AccessToken);
}

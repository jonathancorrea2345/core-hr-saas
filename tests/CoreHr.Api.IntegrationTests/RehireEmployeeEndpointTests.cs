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

/// <summary>
/// HR brings back whoever left, or undoes the termination with the same day, and the history keeps what happened.
/// </summary>
public sealed class RehireEmployeeEndpointTests(DatabaseFixture database)
    : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Path = "/employees";
    private const string Password = "Correct-Horse-9";
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly June = new(2026, 6, 1);

    private WebApplicationFactory<Program> _api = null!;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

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

    private static readonly DateOnly Back = new(2026, 7, 1);

    [Fact]
    public async Task Rehiring_makes_the_employee_active_again_with_the_new_situation_and_the_original_hire_date()
    {
        var hr = await HrAsync();
        var boss = await CreateAsync(hr, Person(hr, "Bea"));
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "resignation"));
        var left = await ReadAsync(hr, ana.Id);

        var response = await RehireAsync(hr, ana.Id, new RehireRequest(Back, hr.OtherPositionId, hr.DepartmentId, boss.WorkEmail));
        var read = await ReadAsync(hr, ana.Id);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(((DateOnly?)null, (Guid?)hr.OtherPositionId, (Guid?)hr.DepartmentId, boss.WorkEmail, ana.HireDate, left.Version + 1),
            (read.TerminatedOn, read.PositionId, read.DepartmentId, read.ManagerEmail, read.HireDate, read.Version));
    }

    [Fact]
    public async Task The_history_keeps_the_termination_and_adds_the_rehire_even_with_the_same_situation()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "dismissal"));

        await RehireAsync(hr, ana.Id, new RehireRequest(Back, hr.PositionId, hr.DepartmentId));
        var history = await HistoryAsync(hr, ana.Id);

        Assert.Equal(
            [(Back, "assignment"), (June, "termination"), (ana.HireDate, "assignment")],
            history.Select(entry => (entry.EffectiveFrom, entry.Kind)));
    }

    [Fact]
    public async Task A_rehire_on_the_day_of_the_termination_with_the_same_situation_leaves_the_history_as_before()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        var before = await HistoryAsync(hr, ana.Id);
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "other"));

        var response = await RehireAsync(hr, ana.Id, new RehireRequest(June, hr.PositionId, hr.DepartmentId));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(before, await HistoryAsync(hr, ana.Id));
        Assert.Null((await ReadAsync(hr, ana.Id)).TerminatedOn);
        Assert.Equal(0, (await ListAsync(hr, "status=terminated")).Total);
    }

    [Fact]
    public async Task A_rehire_on_the_day_of_the_termination_with_another_position_is_a_change_of_that_day()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "other"));

        await RehireAsync(hr, ana.Id, new RehireRequest(June, hr.OtherPositionId, hr.DepartmentId));
        var history = await HistoryAsync(hr, ana.Id);

        Assert.Equal([(June, "Seller"), (ana.HireDate, "Analyst")], history.Select(entry => (entry.EffectiveFrom, entry.PositionName)));
        Assert.DoesNotContain(history, entry => entry.Kind == "termination");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100000)]
    public async Task A_date_before_the_termination_or_in_the_future_is_rejected_and_nothing_changes(int days)
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "other"));
        var left = await ReadAsync(hr, ana.Id);
        var recorded = (await EntriesAsync(hr.Company)).Count;

        var response = await RehireAsync(hr, ana.Id, new RehireRequest(days < 0 ? June.AddDays(days) : Today.AddDays(1), hr.PositionId, hr.DepartmentId));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(EmployeeFields.RehiredOn, await FieldsAsync(response));
        Assert.Equal((June, left.Version), ((await ReadAsync(hr, ana.Id)).TerminatedOn, (await ReadAsync(hr, ana.Id)).Version));
        Assert.Equal(recorded, (await EntriesAsync(hr.Company)).Count);
    }

    [Fact]
    public async Task Missing_fields_are_named_and_so_is_a_missing_version()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "other"));

        var fields = await hr.Client.PostAsJsonAsync($"{Path}/{ana.Id}/rehire", new RehireRequest(null, null, null, Version: 3));
        var version = await hr.Client.PostAsJsonAsync($"{Path}/{ana.Id}/rehire", new RehireRequest(Back, hr.PositionId, hr.DepartmentId));

        Assert.Equal(HttpStatusCode.BadRequest, fields.StatusCode);
        Assert.Equal(new[] { EmployeeFields.RehiredOn, EmployeeFields.Position, EmployeeFields.Department }.Order(), (await FieldsAsync(fields)).Order());
        Assert.Equal(["version"], await FieldsAsync(version));
    }

    [Fact]
    public async Task A_termination_date_without_its_record_is_refused_and_not_an_error()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "resignation"));
        await using (var context = database.CreateAppContext(hr.Company.Id))
        {
            await context.Database.ExecuteSqlAsync($"DELETE FROM employee_terminations WHERE employee_id = {ana.Id}");
        }

        var response = await RehireAsync(hr, ana.Id, new RehireRequest(Back, hr.PositionId, hr.DepartmentId));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(EmployeeProblem.NotTerminatedTitle, await TitleAsync(response));
    }

    [Fact]
    public async Task Someone_who_is_active_cannot_be_rehired()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));

        var response = await RehireAsync(hr, ana.Id, new RehireRequest(Today, hr.PositionId, hr.DepartmentId));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(EmployeeProblem.NotTerminatedTitle, await TitleAsync(response));
    }

    [Fact]
    public async Task An_outdated_version_is_a_conflict_and_nothing_changes()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "other"));
        var left = await ReadAsync(hr, ana.Id);

        var response = await RehireAsync(hr, ana.Id, new RehireRequest(Back, hr.PositionId, hr.DepartmentId, Version: left.Version - 1));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(EmployeeProblem.StaleTitle, await TitleAsync(response));
        Assert.Equal(June, (await ReadAsync(hr, ana.Id)).TerminatedOn);
    }

    [Fact]
    public async Task Another_company_position_department_or_someone_who_left_as_manager_is_unknown()
    {
        var hr = await HrAsync();
        var other = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        var gone = await CreateAsync(hr, Person(hr, "Gus"));
        await TerminateAsync(hr, gone.Id, new TerminationRequest(June, "other"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "other"));
        var foreign = await CreateAsync(other, Person(other, "Zed"));

        var position = await RehireAsync(hr, ana.Id, new RehireRequest(Back, other.PositionId, hr.DepartmentId));
        var department = await RehireAsync(hr, ana.Id, new RehireRequest(Back, hr.PositionId, other.DepartmentId));
        var left = await RehireAsync(hr, ana.Id, new RehireRequest(Back, hr.PositionId, hr.DepartmentId, gone.WorkEmail));
        var stranger = await RehireAsync(hr, ana.Id, new RehireRequest(Back, hr.PositionId, hr.DepartmentId, foreign.WorkEmail));

        Assert.Equal(
            [EmployeeFields.Position, EmployeeFields.Department, EmployeeFields.Manager, EmployeeFields.Manager],
            [.. (await FieldsAsync(position)), .. (await FieldsAsync(department)), .. (await FieldsAsync(left)), .. (await FieldsAsync(stranger))]);
        Assert.Equal(June, (await ReadAsync(hr, ana.Id)).TerminatedOn);
    }

    [Fact]
    public async Task Rehiring_and_annulling_are_audited_with_the_day_and_never_the_reason()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        var eva = await CreateAsync(hr, Person(hr, "Eva"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "death"));
        await TerminateAsync(hr, eva.Id, new TerminationRequest(June, "death"));
        var before = (await EntriesAsync(hr.Company)).Select(entry => entry.Id).ToHashSet();

        await RehireAsync(hr, ana.Id, new RehireRequest(Back, hr.PositionId, hr.DepartmentId));
        await RehireAsync(hr, eva.Id, new RehireRequest(June, hr.PositionId, hr.DepartmentId));

        var added = (await EntriesAsync(hr.Company)).Where(entry => !before.Contains(entry.Id)).ToList();
        var rehired = Assert.Single(added, entry => entry.Action == AuditEntry.EmployeeRehired);
        var annulled = Assert.Single(added, entry => entry.Action == AuditEntry.EmployeeTerminationAnnulled);
        Assert.Equal((ana.Id, EmployeeFields.RehiredOn, "2026-07-01"), (rehired.SubjectId, rehired.Field, rehired.NewValue));
        Assert.Equal((eva.Id, EmployeeFields.TerminatedOn, "2026-06-01"), (annulled.SubjectId, annulled.Field, annulled.OldValue));
        Assert.Equal(2, added.Count);
    }

    [Fact]
    public async Task A_rehired_employee_can_leave_again_and_come_back_once_more()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "other"));
        await RehireAsync(hr, ana.Id, new RehireRequest(Back, hr.PositionId, hr.DepartmentId));
        var second = new DateOnly(2026, 9, 1);

        var again = await TerminateAsync(hr, ana.Id, new TerminationRequest(second, "retirement"));
        var back = await RehireAsync(hr, ana.Id, new RehireRequest(second.AddDays(10), hr.PositionId, hr.DepartmentId));

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (again.StatusCode, back.StatusCode));
        Assert.Equal(
            ["assignment", "termination", "assignment", "termination", "assignment"],
            (await HistoryAsync(hr, ana.Id)).Select(entry => entry.Kind));
    }

    [Fact]
    public async Task Correcting_the_rehire_back_to_the_position_before_the_termination_keeps_its_entry()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "other"));
        await RehireAsync(hr, ana.Id, new RehireRequest(Back, hr.OtherPositionId, hr.DepartmentId));

        var response = await SaveAsync(hr, ana.Id, Person(hr, "Ana") with { PositionId = hr.PositionId, EffectiveFrom = Back });
        var history = await HistoryAsync(hr, ana.Id);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([(Back, "Analyst"), (June, null), (ana.HireDate, "Analyst")], history.Select(entry => (entry.EffectiveFrom, entry.Kind == "termination" ? null : entry.PositionName)));
    }

    [Fact]
    public async Task The_hire_date_cannot_move_past_a_termination()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "other"));
        await RehireAsync(hr, ana.Id, new RehireRequest(Back, hr.PositionId, hr.DepartmentId));

        var response = await SaveAsync(hr, ana.Id, Person(hr, "Ana") with { HireDate = June.AddDays(1) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(EmployeeFields.HireDate, await FieldsAsync(response));
    }

    [Fact]
    public async Task Two_rehires_at_the_same_time_have_one_winner()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "other"));
        var version = (await ReadAsync(hr, ana.Id)).Version;

        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            RehireAsync(hr, ana.Id, new RehireRequest(Back, hr.PositionId, hr.DepartmentId, Version: version))));

        Assert.Equal(
            [HttpStatusCode.NoContent, HttpStatusCode.Conflict],
            responses.Select(response => response.StatusCode).Order());
        Assert.Equal(3, (await HistoryAsync(hr, ana.Id)).Count);
    }

    [Theory]
    [InlineData(AccountRole.CompanyAdmin)]
    [InlineData(AccountRole.PlatformAdmin)]
    public async Task Only_HR_rehires(AccountRole role)
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "other"));
        var client = await SignedInAsync(role, role == AccountRole.PlatformAdmin ? null : hr.Company);

        var response = await client.PostAsJsonAsync($"{Path}/{ana.Id}/rehire", new RehireRequest(Back, hr.PositionId, hr.DepartmentId, Version: 1));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(June, (await ReadAsync(hr, ana.Id)).TerminatedOn);
    }

    [Fact]
    public async Task Someone_who_left_in_another_company_is_as_unknown_as_one_that_does_not_exist()
    {
        var hr = await HrAsync();
        var other = await HrAsync();
        var zed = await CreateAsync(other, Person(other, "Zed"));
        await TerminateAsync(other, zed.Id, new TerminationRequest(June, "other"));

        var foreign = await RehireAsync(hr, zed.Id, new RehireRequest(Back, hr.PositionId, hr.DepartmentId, Version: 2));
        var missing = await RehireAsync(hr, Guid.NewGuid(), new RehireRequest(Back, hr.PositionId, hr.DepartmentId, Version: 2));

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (foreign.StatusCode, missing.StatusCode));
        Assert.Equal(June, (await ReadAsync(other, zed.Id)).TerminatedOn);
    }

    private static async Task<HttpResponseMessage> RehireAsync(Hr hr, Guid id, RehireRequest request)
    {
        // The version the employee has now, unless the request names one or the employee does not exist.
        var version = request.Version;
        if (version is null && (await hr.Client.GetAsync($"{Path}/{id}")) is { IsSuccessStatusCode: true } found)
        {
            version = (await found.Content.ReadFromJsonAsync<EmployeeResponse>())!.Version;
        }

        return await hr.Client.PostAsJsonAsync($"{Path}/{id}/rehire", request with { Version = version ?? 1 });
    }

    // Terminates with the version the employee has now, unless the request names one.
    private static async Task<HttpResponseMessage> TerminateAsync(Hr hr, Guid id, TerminationRequest request) =>
        await hr.Client.PostAsJsonAsync($"{Path}/{id}/termination", request with { Version = request.Version ?? (await ReadAsync(hr, id)).Version });

    private static async Task<EmployeeListResponse> ListAsync(Hr hr, string query) =>
        (await hr.Client.GetFromJsonAsync<EmployeeListResponse>($"{Path}?{query}"))!;

    // Edits with the version the employee has now.
    private static async Task<HttpResponseMessage> SaveAsync(Hr hr, Guid id, EmployeeRequest request) =>
        await hr.Client.PutAsJsonAsync($"{Path}/{id}", request with { Version = (await ReadAsync(hr, id)).Version });

    private static async Task<EmployeeResponse> CreateAsync(Hr hr, EmployeeRequest request)
    {
        var response = await hr.Client.PostAsJsonAsync(Path, request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<EmployeeResponse>())!;
    }

    private static async Task<EmployeeResponse> ReadAsync(Hr hr, Guid id) =>
        (await hr.Client.GetFromJsonAsync<EmployeeResponse>($"{Path}/{id}"))!;

    private static async Task<List<EmployeeHistoryEntry>> HistoryAsync(Hr hr, Guid id) =>
        (await hr.Client.GetFromJsonAsync<List<EmployeeHistoryEntry>>($"{Path}/{id}/history"))!;

    private static EmployeeRequest Person(Hr hr, string name) => hr.NewEmployee() with
    {
        FirstName = name,
        DocumentNumber = $"DOC-{name}",
        WorkEmail = $"{name.ToLowerInvariant()}@andina.example",
    };

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ProblemDetails>())?.Title;

    private static async Task<ICollection<string>> FieldsAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys;

    private async Task<List<AuditEntry>> EntriesAsync(Company company)
    {
        await using var context = database.CreateAppContext(company.Id);

        return await context.AuditEntries.ToListAsync();
    }

    private async Task<Hr> HrAsync()
    {
        var company = Company.Create($"terminate-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
        var department = Department.Create(company.Id, "Sales", Now);
        var position = Position.Create(company.Id, "Analyst", Now);
        var other = Position.Create(company.Id, "Seller", Now);
        var type = IdentityDocumentType.Create(company.Id, "Passport", Now);
        await using (var context = database.CreateAppContext(company.Id))
        {
            context.AddRange(company, department, position, other, type);
            await context.SaveChangesAsync();
        }

        return new Hr(await SignedInAsync(AccountRole.Hr, company), company, type.Id, position.Id, other.Id, department.Id);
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
            "Ana", "Restrepo", DocumentTypeId, "AB-123", "ana@andina.example", new DateOnly(2026, 3, 1), PositionId, DepartmentId, Version: 1);
    }

    private sealed record TokenResponse(string AccessToken);
}

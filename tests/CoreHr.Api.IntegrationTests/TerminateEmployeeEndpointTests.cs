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
/// HR terminates an employee, whoever left can no longer be edited or named as a manager, and the list tells
/// who is active from who left.
/// </summary>
public sealed class TerminateEmployeeEndpointTests(DatabaseFixture database)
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

    [Fact]
    public async Task Terminating_an_employee_keeps_the_record_without_position_department_or_manager()
    {
        var hr = await HrAsync();
        var boss = await CreateAsync(hr, Person(hr, "Bea"));
        var ana = await CreateAsync(hr, Person(hr, "Ana") with { ManagerEmail = boss.WorkEmail });

        var response = await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "resignation"));
        var read = await ReadAsync(hr, ana.Id);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal((June, (Guid?)null, (Guid?)null, (string?)null, "ana@andina.example"),
            (read.TerminatedOn, read.PositionId, read.DepartmentId, read.ManagerEmail, read.WorkEmail));
        Assert.Equal(ana.Version + 1, read.Version);
    }

    [Fact]
    public async Task The_document_and_work_email_of_whoever_left_stay_taken()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "other"));

        var again = await hr.Client.PostAsJsonAsync(Path, Person(hr, "Ana") with { DocumentNumber = "OTHER-1" });
        var document = await hr.Client.PostAsJsonAsync(Path, Person(hr, "Zoe") with { DocumentNumber = "DOC-Ana" });

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(EmployeeProblem.DuplicateWorkEmailTitle, await TitleAsync(again));
        Assert.Equal(HttpStatusCode.Conflict, document.StatusCode);
    }

    [Fact]
    public async Task A_third_party_takes_every_report_with_an_entry_in_their_history()
    {
        var hr = await HrAsync();
        var leaving = await CreateAsync(hr, Person(hr, "Lia"));
        var first = await CreateAsync(hr, Person(hr, "Ana") with { ManagerEmail = leaving.WorkEmail });
        var second = await CreateAsync(hr, Person(hr, "Eva") with { ManagerEmail = leaving.WorkEmail });
        var third = await CreateAsync(hr, Person(hr, "Tom"));

        var response = await TerminateAsync(hr, leaving.Id, new TerminationRequest(June, "dismissal", NewManagerEmail: third.WorkEmail));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        foreach (var report in new[] { first, second })
        {
            var read = await ReadAsync(hr, report.Id);
            var history = await HistoryAsync(hr, report.Id);
            Assert.Equal((third.WorkEmail, report.Version + 1), (read.ManagerEmail, read.Version));
            Assert.Equal((June, "Tom Restrepo"), (history[0].EffectiveFrom, history[0].ManagerName));
            Assert.Equal(2, history.Count);
        }
    }

    [Fact]
    public async Task One_of_the_reports_inherits_the_manager_and_the_rest_report_to_them()
    {
        var hr = await HrAsync();
        var boss = await CreateAsync(hr, Person(hr, "Bea"));
        var leaving = await CreateAsync(hr, Person(hr, "Lia") with { ManagerEmail = boss.WorkEmail });
        var ana = await CreateAsync(hr, Person(hr, "Ana") with { ManagerEmail = leaving.WorkEmail });
        var eva = await CreateAsync(hr, Person(hr, "Eva") with { ManagerEmail = leaving.WorkEmail });

        var response = await TerminateAsync(hr, leaving.Id, new TerminationRequest(June, "retirement", NewManagerEmail: ana.WorkEmail));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal((boss.WorkEmail, ana.WorkEmail),
            ((await ReadAsync(hr, ana.Id)).ManagerEmail, (await ReadAsync(hr, eva.Id)).ManagerEmail));
    }

    [Fact]
    public async Task Terminating_is_recorded_without_the_reason_and_each_report_as_a_change_of_manager()
    {
        var hr = await HrAsync();
        var leaving = await CreateAsync(hr, Person(hr, "Lia"));
        var ana = await CreateAsync(hr, Person(hr, "Ana") with { ManagerEmail = leaving.WorkEmail });
        var eva = await CreateAsync(hr, Person(hr, "Eva") with { ManagerEmail = leaving.WorkEmail });
        var tom = await CreateAsync(hr, Person(hr, "Tom"));
        var before = (await EntriesAsync(hr.Company)).Select(entry => entry.Id).ToHashSet();

        await TerminateAsync(hr, leaving.Id, new TerminationRequest(June, "death", NewManagerEmail: tom.WorkEmail));

        var added = (await EntriesAsync(hr.Company)).Where(entry => !before.Contains(entry.Id)).ToList();
        Assert.Equal(3, added.Count);
        var terminated = Assert.Single(added, entry => entry.Action == AuditEntry.EmployeeTerminated);
        Assert.Equal((leaving.Id, "2026-06-01"), (terminated.SubjectId, terminated.NewValue));
        Assert.Equal(
            new[] { ana.Id, eva.Id }.Order(),
            added.Where(entry => entry.Action == AuditEntry.EmployeeEdited).Select(entry => entry.SubjectId!.Value).Order());
        Assert.All(
            added.Where(entry => entry.Action == AuditEntry.EmployeeEdited),
            entry => Assert.Equal((EmployeeFields.Manager, leaving.Id.ToString(), tom.Id.ToString()),
                (entry.Field, entry.OldValue, entry.NewValue)));
        Assert.DoesNotContain(added, entry => entry.Field == EmployeeFields.Reason
            || entry.OldValue?.Contains("death", StringComparison.OrdinalIgnoreCase) == true
            || entry.NewValue?.Contains("death", StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    public async Task Reports_need_a_new_manager_who_is_active_and_does_not_depend_on_them()
    {
        var hr = await HrAsync();
        var leaving = await CreateAsync(hr, Person(hr, "Lia"));
        var ana = await CreateAsync(hr, Person(hr, "Ana") with { ManagerEmail = leaving.WorkEmail });
        var deep = await CreateAsync(hr, Person(hr, "Dan") with { ManagerEmail = ana.WorkEmail });
        var gone = await CreateAsync(hr, Person(hr, "Gus"));
        await TerminateAsync(hr, gone.Id, new TerminationRequest(June, "other"));
        var recorded = (await EntriesAsync(hr.Company)).Count;

        foreach (var typed in new string?[] { null, " ", "nobody@andina.example", "not an email", gone.WorkEmail, leaving.WorkEmail, deep.WorkEmail })
        {
            var response = await TerminateAsync(hr, leaving.Id, new TerminationRequest(June, "other", NewManagerEmail: typed));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains(EmployeeFields.NewManager, await FieldsAsync(response));
        }

        Assert.Null((await ReadAsync(hr, leaving.Id)).TerminatedOn);
        Assert.Equal(leaving.WorkEmail, (await ReadAsync(hr, ana.Id)).ManagerEmail);
        Assert.Equal(recorded, (await EntriesAsync(hr.Company)).Count);
    }

    [Fact]
    public async Task Nobody_is_needed_as_new_manager_when_there_are_no_reports()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));

        var response = await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "other", NewManagerEmail: null));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task The_date_cannot_be_future_before_the_hire_before_the_last_change_or_before_a_report_changed()
    {
        var hr = await HrAsync();
        var leaving = await CreateAsync(hr, Person(hr, "Lia"));
        var ana = await CreateAsync(hr, Person(hr, "Ana") with { ManagerEmail = leaving.WorkEmail });
        var tom = await CreateAsync(hr, Person(hr, "Tom"));
        var late = new DateOnly(2026, 8, 15);
        await SaveAsync(hr, leaving.Id, Person(hr, "Lia") with { PositionId = hr.OtherPositionId, EffectiveFrom = June });
        await SaveAsync(hr, ana.Id, Person(hr, "Ana") with
        {
            ManagerEmail = leaving.WorkEmail, PositionId = hr.OtherPositionId, EffectiveFrom = late,
        });
        var recorded = (await EntriesAsync(hr.Company)).Count;

        DateOnly[] rejected = [Today.AddDays(1), new(2026, 2, 28), June.AddDays(-1), late.AddDays(-1)];
        foreach (var date in rejected)
        {
            var response = await TerminateAsync(hr, leaving.Id, new TerminationRequest(date, "other", NewManagerEmail: tom.WorkEmail));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains(EmployeeFields.TerminatedOn, await FieldsAsync(response));
        }

        var accepted = await TerminateAsync(hr, leaving.Id, new TerminationRequest(late, "other", NewManagerEmail: tom.WorkEmail));

        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        Assert.Equal(recorded + 2, (await EntriesAsync(hr.Company)).Count);
    }

    [Fact]
    public async Task Nobody_who_has_not_started_can_be_terminated()
    {
        var hr = await HrAsync();
        var future = await CreateAsync(hr, Person(hr, "Fay") with { HireDate = Today.AddDays(30) });

        var response = await TerminateAsync(hr, future.Id, new TerminationRequest(Today, "other"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null((await ReadAsync(hr, future.Id)).TerminatedOn);
    }

    [Fact]
    public async Task A_missing_or_unknown_date_reason_or_version_is_named()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        var version = ana.Version;

        var date = await PostAsync(hr, ana.Id, new TerminationRequest(null, "other", version));
        var missingReason = await PostAsync(hr, ana.Id, new TerminationRequest(June, null, version));
        var unknownReason = await PostAsync(hr, ana.Id, new TerminationRequest(June, "quit", version));
        var noVersion = await PostAsync(hr, ana.Id, new TerminationRequest(June, "other", null));

        Assert.Equal([HttpStatusCode.BadRequest], new[] { date, missingReason, unknownReason, noVersion }.Select(r => r.StatusCode).Distinct());
        Assert.Contains(EmployeeFields.TerminatedOn, await FieldsAsync(date));
        Assert.Contains(EmployeeFields.Reason, await FieldsAsync(missingReason));
        Assert.Contains(EmployeeFields.Reason, await FieldsAsync(unknownReason));
        Assert.Contains("version", await FieldsAsync(noVersion));
        Assert.Null((await ReadAsync(hr, ana.Id)).TerminatedOn);
    }

    [Fact]
    public async Task Someone_already_gone_or_changed_since_it_was_read_is_a_conflict_and_nothing_is_recorded()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        var eva = await CreateAsync(hr, Person(hr, "Eva"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "other"));
        var recorded = (await EntriesAsync(hr.Company)).Count;

        var again = await TerminateAsync(hr, ana.Id, new TerminationRequest(June.AddDays(1), "other"));
        var stale = await PostAsync(hr, eva.Id, new TerminationRequest(June, "other", eva.Version + 1));

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(EmployeeProblem.TerminatedTitle, await TitleAsync(again));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(EmployeeProblem.StaleTitle, await TitleAsync(stale));
        Assert.Equal(recorded, (await EntriesAsync(hr.Company)).Count);
    }

    [Fact]
    public async Task Whoever_left_cannot_be_edited()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(June, "other"));
        var recorded = (await EntriesAsync(hr.Company)).Count;

        var response = await SaveAsync(hr, ana.Id, Person(hr, "Ana") with { Phone = "300" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(EmployeeProblem.TerminatedTitle, await TitleAsync(response));
        Assert.Equal(recorded, (await EntriesAsync(hr.Company)).Count);
    }

    [Fact]
    public async Task Whoever_left_cannot_be_named_as_a_manager()
    {
        var hr = await HrAsync();
        var gone = await CreateAsync(hr, Person(hr, "Gus"));
        var eva = await CreateAsync(hr, Person(hr, "Eva"));
        await TerminateAsync(hr, gone.Id, new TerminationRequest(June, "other"));

        var created = await hr.Client.PostAsJsonAsync(Path, Person(hr, "Zoe") with { ManagerEmail = gone.WorkEmail });
        var edited = await SaveAsync(hr, eva.Id, Person(hr, "Eva") with { ManagerEmail = gone.WorkEmail });

        Assert.Equal([HttpStatusCode.BadRequest], new[] { created, edited }.Select(r => r.StatusCode).Distinct());
        Assert.Contains(EmployeeFields.Manager, await FieldsAsync(created));
        Assert.Contains(EmployeeFields.Manager, await FieldsAsync(edited));
    }

    [Fact]
    public async Task Another_company_employee_is_as_missing_as_one_that_does_not_exist()
    {
        var hr = await HrAsync();
        var other = await HrAsync();
        var foreign = await CreateAsync(other, Person(other, "Ana"));

        var response = await PostAsync(hr, foreign.Id, new TerminationRequest(June, "other", foreign.Version));
        var missing = await PostAsync(hr, Guid.NewGuid(), new TerminationRequest(June, "other", 1));

        Assert.Equal([HttpStatusCode.NotFound], new[] { response, missing }.Select(r => r.StatusCode).Distinct());
        Assert.Null((await ReadAsync(other, foreign.Id)).TerminatedOn);
    }

    [Theory]
    [InlineData(AccountRole.CompanyAdmin)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Employee)]
    [InlineData(AccountRole.PlatformAdmin)]
    public async Task Only_HR_can_terminate(AccountRole role)
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        var client = await SignedInAsync(role, role == AccountRole.PlatformAdmin ? null : hr.Company);

        var response = await client.PostAsJsonAsync($"{Path}/{ana.Id}/termination", new TerminationRequest(June, "other", ana.Version));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null((await ReadAsync(hr, ana.Id)).TerminatedOn);
    }

    [Fact]
    public async Task Without_a_session_nothing_is_offered() =>
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await _api.CreateClient().PostAsJsonAsync($"{Path}/{Guid.NewGuid()}/termination", new TerminationRequest(June, "other", 1))).StatusCode);

    [Fact]
    public async Task Two_terminations_at_the_same_moment_only_one_wins()
    {
        var hr = await HrAsync();

        for (var round = 0; round < 5; round++)
        {
            var ana = await CreateAsync(hr, Person(hr, $"A{round}"));
            var request = new TerminationRequest(June, "other", ana.Version);

            var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PostAsync(hr, ana.Id, request)));

            Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.NoContent));
            Assert.All(responses.Where(response => response.StatusCode != HttpStatusCode.NoContent),
                response => Assert.Equal(HttpStatusCode.Conflict, response.StatusCode));
        }
    }

    [Fact]
    public async Task Naming_someone_manager_while_they_leave_never_leaves_a_manager_who_left()
    {
        var hr = await HrAsync();

        for (var round = 0; round < 5; round++)
        {
            var leaving = await CreateAsync(hr, Person(hr, $"L{round}"));
            var newcomer = await CreateAsync(hr, Person(hr, $"N{round}"));
            var tom = await CreateAsync(hr, Person(hr, $"T{round}"));

            await Task.WhenAll(
                PostAsync(hr, leaving.Id, new TerminationRequest(Today, "other", leaving.Version, tom.WorkEmail)),
                hr.Client.PutAsJsonAsync($"{Path}/{newcomer.Id}", Person(hr, $"N{round}") with
                {
                    ManagerEmail = leaving.WorkEmail, Version = newcomer.Version,
                }));

            var read = await ReadAsync(hr, newcomer.Id);
            Assert.Contains(read.ManagerEmail, new string?[] { null, tom.WorkEmail });
        }
    }

    [Fact]
    public async Task The_list_shows_only_active_employees_unless_asked_for_those_who_left()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        var gone = await CreateAsync(hr, Person(hr, "Gus"));
        await TerminateAsync(hr, gone.Id, new TerminationRequest(June, "other"));

        var byDefault = await ListAsync(hr, "");
        var active = await ListAsync(hr, "status=active");
        var left = await ListAsync(hr, "status=terminated");

        Assert.Equal([ana.Id], byDefault.Items.Select(item => item.Id));
        Assert.Equal([ana.Id], active.Items.Select(item => item.Id));
        Assert.Equal(1, active.Total);
        Assert.Equal([gone.Id], left.Items.Select(item => item.Id));
        Assert.Equal(1, left.Total);
        var row = left.Items.Single();
        Assert.Equal(((string?)null, (string?)null, (Guid?)null, (DateOnly?)June), (row.PositionName, row.DepartmentName, row.DepartmentId, row.TerminatedOn));
        Assert.Equal(("Gus", "gus@andina.example"), (row.FirstName, row.WorkEmail));
        Assert.Null(byDefault.Items.Single().TerminatedOn);
    }

    [Fact]
    public async Task The_status_combines_with_the_name_and_leaves_nobody_out_by_department_or_position()
    {
        var hr = await HrAsync();
        var gus = await CreateAsync(hr, Person(hr, "Gus"));
        var gina = await CreateAsync(hr, Person(hr, "Gina"));
        await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, gus.Id, new TerminationRequest(June, "other"));
        await TerminateAsync(hr, gina.Id, new TerminationRequest(June, "other"));

        var byName = await ListAsync(hr, "status=terminated&name=gus");
        var byDepartment = await ListAsync(hr, $"status=terminated&departmentId={hr.DepartmentId}");
        var byPosition = await ListAsync(hr, $"status=terminated&positionId={hr.PositionId}");
        var both = await ListAsync(hr, "status=terminated");

        Assert.Equal([gus.Id], byName.Items.Select(item => item.Id));
        Assert.Equal((0, 0), (byDepartment.Total, byPosition.Total));
        Assert.Equal(2, both.Total);
    }

    [Fact]
    public async Task A_status_that_is_not_known_lists_nobody()
    {
        var hr = await HrAsync();
        await CreateAsync(hr, Person(hr, "Ana"));

        var response = await ListAsync(hr, "status=everyone");

        Assert.Equal((0, 0), (response.Total, response.Items.Count));
    }

    [Fact]
    public async Task A_report_that_has_not_started_yet_does_not_block_the_termination_of_their_manager()
    {
        var hr = await HrAsync();
        var leaving = await CreateAsync(hr, Person(hr, "Lia"));
        var third = await CreateAsync(hr, Person(hr, "Tom"));
        var newcomer = await CreateAsync(hr, Person(hr, "Ana") with { ManagerEmail = leaving.WorkEmail, HireDate = Today.AddDays(5) });

        var response = await TerminateAsync(hr, leaving.Id, new TerminationRequest(Today, "dismissal", NewManagerEmail: third.WorkEmail));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(third.WorkEmail, (await ReadAsync(hr, newcomer.Id)).ManagerEmail);
    }

    [Fact]
    public async Task The_history_of_whoever_left_shows_the_termination_first_with_its_date_and_reason()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await TerminateAsync(hr, ana.Id, new TerminationRequest(Today, "retirement"));

        var history = await HistoryAsync(hr, ana.Id);

        Assert.Equal(2, history.Count);
        Assert.Equal((Today, "termination", "retirement"), (history[0].EffectiveFrom, history[0].Kind, history[0].Reason));
        Assert.Equal(("assignment", null), (history[1].Kind, history[1].Reason));
    }

    private static async Task<EmployeeListResponse> ListAsync(Hr hr, string query) =>
        (await hr.Client.GetFromJsonAsync<EmployeeListResponse>($"{Path}?{query}"))!;

    private static async Task<HttpResponseMessage> PostAsync(Hr hr, Guid id, TerminationRequest request) =>
        await hr.Client.PostAsJsonAsync($"{Path}/{id}/termination", request);

    // Terminates with the version the employee has now, unless the request names one.
    private static async Task<HttpResponseMessage> TerminateAsync(Hr hr, Guid id, TerminationRequest request) =>
        await PostAsync(hr, id, request with { Version = request.Version ?? (await ReadAsync(hr, id)).Version });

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

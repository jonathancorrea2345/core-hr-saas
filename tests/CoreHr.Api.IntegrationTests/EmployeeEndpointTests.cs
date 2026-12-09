using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using CoreHr.Api.IntegrationTests.Mail;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Application.Mail;
using CoreHr.Contracts.Authentication;
using CoreHr.Contracts.Departments;
using CoreHr.Contracts.DocumentTypes;
using CoreHr.Contracts.Employees;
using CoreHr.Contracts.Positions;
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
using Xunit.Abstractions;

namespace CoreHr.Api.IntegrationTests;

/// <summary>HR registers, reads and edits the employees of its company.</summary>
public sealed class EmployeeEndpointTests(DatabaseFixture database, ITestOutputHelper output)
    : IClassFixture<DatabaseFixture>, IAsyncLifetime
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

    [Fact]
    public async Task An_edit_over_older_data_is_a_conflict_that_changes_and_records_nothing()
    {
        var hr = await HrAsync();
        var created = await CreateAsync(hr, hr.NewEmployee());
        var first = await hr.Client.PutAsJsonAsync($"{Path}/{created.Id}", hr.NewEmployee() with { LastName = "Gil" });
        var recorded = (await EntriesAsync(hr.Company)).Count;

        var second = await hr.Client.PutAsJsonAsync($"{Path}/{created.Id}", hr.NewEmployee() with { Phone = "300 999" });
        var read = await hr.Client.GetFromJsonAsync<EmployeeResponse>($"{Path}/{created.Id}");

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.Conflict), (first.StatusCode, second.StatusCode));
        Assert.Equal(EmployeeProblem.StaleTitle, await TitleAsync(second));
        Assert.Equal((1, 2), (created.Version, read!.Version));
        Assert.Equal(("Gil", null), (read.LastName, read.Phone));
        Assert.Equal(recorded, (await EntriesAsync(hr.Company)).Count);
    }

    [Fact]
    public async Task Of_simultaneous_edits_of_one_version_only_one_is_saved()
    {
        var hr = await HrAsync();
        var created = await CreateAsync(hr, hr.NewEmployee());

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(index =>
            hr.Client.PutAsJsonAsync($"{Path}/{created.Id}", hr.NewEmployee() with { Phone = $"300 {index}" })));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(5, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task An_edit_without_the_version_is_rejected()
    {
        var hr = await HrAsync();
        var created = await CreateAsync(hr, hr.NewEmployee());

        var response = await hr.Client.PutAsJsonAsync(
            $"{Path}/{created.Id}", hr.NewEmployee() with { LastName = "Gil", Version = null });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Equal(["version"], problem!.Errors.Keys);
        Assert.Equal("Restrepo", (await hr.Client.GetFromJsonAsync<EmployeeResponse>($"{Path}/{created.Id}"))!.LastName);
    }

    // ---- Manager

    [Fact]
    public async Task HR_names_the_manager_by_work_email_and_removes_it_by_sending_none()
    {
        var hr = await HrAsync();
        var boss = await CreateAsync(hr, Person(hr, "Bea"));
        var ana = await CreateAsync(hr, Person(hr, "Ana") with { ManagerEmail = " BEA@andina.example " });

        var read = await ReadAsync(hr, ana.Id);
        var removed = await hr.Client.PutAsJsonAsync($"{Path}/{ana.Id}", Person(hr, "Ana") with { ManagerEmail = "  " });
        var after = await ReadAsync(hr, ana.Id);

        Assert.Equal(("bea@andina.example", "Bea Restrepo"), (ana.ManagerEmail, ana.ManagerName));
        Assert.Equal(("bea@andina.example", "Bea Restrepo"), (read.ManagerEmail, read.ManagerName));
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal((null, null), (after.ManagerEmail, after.ManagerName));
        Assert.Null((await ReadAsync(hr, boss.Id)).ManagerEmail);
    }

    [Fact]
    public async Task An_unknown_manager_is_named_as_a_field_the_same_for_another_company()
    {
        var hr = await HrAsync();
        var other = await HrAsync();
        await CreateAsync(other, Person(other, "Otto"));
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        var answers = new List<string>();

        foreach (var email in new[] { "otto@andina.example", "nobody@andina.example", "not an email" })
        {
            var edited = await hr.Client.PutAsJsonAsync(
                $"{Path}/{ana.Id}", Person(hr, "Ana") with { LastName = "Gil", ManagerEmail = email });
            var created = await hr.Client.PostAsJsonAsync(Path, Person(hr, "Zoe") with { ManagerEmail = email });

            Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.BadRequest), (edited.StatusCode, created.StatusCode));
            var problem = await edited.Content.ReadFromJsonAsync<ValidationProblemDetails>();
            Assert.Equal([EmployeeFields.Manager], problem!.Errors.Keys);
            answers.Add(problem.Errors[EmployeeFields.Manager].Single());
        }

        Assert.Single(answers.Distinct());
        Assert.Equal(("Restrepo", 1), ((await ReadAsync(hr, ana.Id)).LastName, await CountAsync(hr.Company)));
    }

    [Fact]
    public async Task Nobody_reports_to_themselves_or_to_someone_below_them()
    {
        var hr = await HrAsync();
        var a = await CreateAsync(hr, Person(hr, "A"));
        await CreateAsync(hr, Person(hr, "B") with { ManagerEmail = "a@andina.example" });
        await CreateAsync(hr, Person(hr, "C") with { ManagerEmail = "b@andina.example" });
        var recorded = (await EntriesAsync(hr.Company)).Count;

        HttpResponseMessage[] responses =
        [
            await hr.Client.PutAsJsonAsync($"{Path}/{a.Id}", Person(hr, "A") with { ManagerEmail = "c@andina.example" }),
            await hr.Client.PutAsJsonAsync($"{Path}/{a.Id}", Person(hr, "A") with { ManagerEmail = "A@andina.example" }),
            // The email the same request gives the employee is theirs too.
            await hr.Client.PutAsJsonAsync(
                $"{Path}/{a.Id}", Person(hr, "A") with { WorkEmail = "new@andina.example", ManagerEmail = "new@andina.example" }),
            await hr.Client.PostAsJsonAsync(Path, Person(hr, "D") with { ManagerEmail = "d@andina.example" }),
        ];

        foreach (var response in responses)
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal(EmployeeProblem.ReportingCycleTitle, await TitleAsync(response));
        }

        Assert.Equal(((string?)null, "a@andina.example"), ((await ReadAsync(hr, a.Id)).ManagerEmail, (await ReadAsync(hr, a.Id)).WorkEmail));
        Assert.Equal(3, await CountAsync(hr.Company));
        Assert.Equal(recorded, (await EntriesAsync(hr.Company)).Count);
    }

    [Fact]
    public async Task Crossed_assignments_at_the_same_moment_cannot_close_a_cycle()
    {
        var hr = await HrAsync();

        for (var round = 0; round < 5; round++)
        {
            var left = await CreateAsync(hr, Person(hr, $"L{round}"));
            var right = await CreateAsync(hr, Person(hr, $"R{round}"));

            var responses = await Task.WhenAll(
                hr.Client.PutAsJsonAsync($"{Path}/{left.Id}", Person(hr, $"L{round}") with { ManagerEmail = right.WorkEmail }),
                hr.Client.PutAsJsonAsync($"{Path}/{right.Id}", Person(hr, $"R{round}") with { ManagerEmail = left.WorkEmail }));

            Assert.Equal(
                [HttpStatusCode.NoContent, HttpStatusCode.Conflict],
                responses.Select(response => response.StatusCode).Order());
        }
    }

    [Fact]
    public async Task A_change_of_manager_is_recorded_with_ids_only()
    {
        var hr = await HrAsync();
        var bea = await CreateAsync(hr, Person(hr, "Bea"));
        var carl = await CreateAsync(hr, Person(hr, "Carl"));
        var ana = await CreateAsync(hr, Person(hr, "Ana") with { ManagerEmail = bea.WorkEmail });

        await hr.Client.PutAsJsonAsync($"{Path}/{ana.Id}", Person(hr, "Ana") with { ManagerEmail = carl.WorkEmail });

        Assert.Equal(
            [(AuditEntry.EmployeeCreated, null, bea.Id.ToString()), (AuditEntry.EmployeeEdited, bea.Id.ToString(), carl.Id.ToString())],
            (await EntriesAsync(hr.Company))
                .Where(entry => entry.Field == EmployeeFields.Manager)
                .OrderBy(entry => entry.OccurredAt)
                .Select(entry => (entry.Action, entry.OldValue, entry.NewValue)));
    }

    [Fact]
    public async Task A_new_work_email_of_a_manager_outdates_the_forms_of_those_who_report_to_them()
    {
        var hr = await HrAsync();
        var boss = await CreateAsync(hr, Person(hr, "Bea"));
        var ana = await CreateAsync(hr, Person(hr, "Ana") with { ManagerEmail = boss.WorkEmail });
        // Ana's form is open here, holding the email Bea had.
        var open = Person(hr, "Ana") with { Phone = "300 999", ManagerEmail = boss.WorkEmail, Version = ana.Version };
        await hr.Client.PutAsJsonAsync($"{Path}/{boss.Id}", Person(hr, "Bea") with { WorkEmail = "bea.new@andina.example" });
        // And someone else gets the email Bea left behind.
        await CreateAsync(hr, Person(hr, "Carl") with { WorkEmail = boss.WorkEmail });
        var recorded = (await EntriesAsync(hr.Company)).Count;

        var response = await hr.Client.PutAsJsonAsync($"{Path}/{ana.Id}", open);
        var read = await ReadAsync(hr, ana.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(EmployeeProblem.StaleTitle, await TitleAsync(response));
        Assert.Equal(("bea.new@andina.example", (string?)null), (read.ManagerEmail, read.Phone));
        Assert.Equal(recorded, (await EntriesAsync(hr.Company)).Count);
    }

    [Fact]
    public async Task Other_changes_of_a_manager_leave_the_forms_of_their_reports_valid()
    {
        var hr = await HrAsync();
        var boss = await CreateAsync(hr, Person(hr, "Bea"));
        var ana = await CreateAsync(hr, Person(hr, "Ana") with { ManagerEmail = boss.WorkEmail });

        await hr.Client.PutAsJsonAsync($"{Path}/{boss.Id}", Person(hr, "Bea") with { Phone = "300 111" });

        Assert.Equal(ana.Version, (await ReadAsync(hr, ana.Id)).Version);
    }

    // ---- History

    private static readonly DateOnly Hired = new(2026, 3, 1);

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static async Task<List<EmployeeHistoryEntry>> HistoryAsync(Hr hr, Guid id) =>
        (await hr.Client.GetFromJsonAsync<List<EmployeeHistoryEntry>>($"{Path}/{id}/history"))!;

    // Edits with the version the employee has now.
    private static async Task<HttpResponseMessage> SaveAsync(Hr hr, Guid id, EmployeeRequest request) =>
        await hr.Client.PutAsJsonAsync($"{Path}/{id}", request with { Version = (await ReadAsync(hr, id)).Version });

    [Fact]
    public async Task The_history_starts_at_the_hire_date_and_grows_with_position_department_or_manager()
    {
        var hr = await HrAsync();
        var boss = await CreateAsync(hr, Person(hr, "Bea"));
        var ana = await CreateAsync(hr, Person(hr, "Ana") with { EffectiveFrom = Today });
        var june = new DateOnly(2026, 6, 1);

        await SaveAsync(hr, ana.Id, Person(hr, "Ana") with { PositionId = hr.OtherPositionId, EffectiveFrom = june });
        await SaveAsync(hr, ana.Id, Person(hr, "Ana") with { PositionId = hr.OtherPositionId, ManagerEmail = boss.WorkEmail });
        // Other data leaves the history alone, whatever the date says.
        var phone = await SaveAsync(hr, ana.Id, Person(hr, "Ana") with
        {
            PositionId = hr.OtherPositionId, ManagerEmail = boss.WorkEmail, Phone = "300", EffectiveFrom = Today.AddYears(1),
        });

        Assert.Equal(HttpStatusCode.NoContent, phone.StatusCode);
        Assert.Equal(
            [
                new EmployeeHistoryEntry(Today, "Seller", "Sales", "Bea Restrepo"),
                new EmployeeHistoryEntry(june, "Seller", "Sales", null),
                new EmployeeHistoryEntry(Hired, "Analyst", "Sales", null),
            ],
            await HistoryAsync(hr, ana.Id));
    }

    [Theory]
    [InlineData(1)] // tomorrow
    [InlineData(-3000)] // before the hire date
    public async Task A_date_that_is_not_allowed_is_named_and_nothing_changes(int daysFromToday)
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        var recorded = (await EntriesAsync(hr.Company)).Count;

        var response = await SaveAsync(hr, ana.Id, Person(hr, "Ana") with
        {
            LastName = "Gil", PositionId = hr.OtherPositionId, EffectiveFrom = Today.AddDays(daysFromToday),
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Equal([EmployeeFields.EffectiveFrom], problem!.Errors.Keys);
        var read = await ReadAsync(hr, ana.Id);
        Assert.Equal(("Restrepo", hr.PositionId, 1), (read.LastName, read.PositionId, read.Version));
        Assert.Single(await HistoryAsync(hr, ana.Id));
        Assert.Equal(recorded, (await EntriesAsync(hr.Company)).Count);
    }

    [Fact]
    public async Task The_hire_date_moves_the_first_entry_but_not_past_the_first_change()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        await SaveAsync(hr, ana.Id, Person(hr, "Ana") with { PositionId = hr.OtherPositionId, EffectiveFrom = new DateOnly(2026, 6, 1) });

        var moved = await SaveAsync(hr, ana.Id, Person(hr, "Ana") with { PositionId = hr.OtherPositionId, HireDate = new DateOnly(2026, 2, 1) });
        var past = await SaveAsync(hr, ana.Id, Person(hr, "Ana") with { PositionId = hr.OtherPositionId, HireDate = new DateOnly(2026, 6, 1) });

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.BadRequest), (moved.StatusCode, past.StatusCode));
        var problem = await past.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Equal([EmployeeFields.HireDate], problem!.Errors.Keys);
        Assert.Equal(
            [new DateOnly(2026, 6, 1), new DateOnly(2026, 2, 1)],
            (await HistoryAsync(hr, ana.Id)).Select(entry => entry.EffectiveFrom));
        Assert.Equal(new DateOnly(2026, 2, 1), (await ReadAsync(hr, ana.Id)).HireDate);
    }

    [Fact]
    public async Task A_mistake_undone_on_the_same_date_leaves_no_trace_in_the_history()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));

        await SaveAsync(hr, ana.Id, Person(hr, "Ana") with { PositionId = hr.OtherPositionId });
        await SaveAsync(hr, ana.Id, Person(hr, "Ana"));

        Assert.Equal([new EmployeeHistoryEntry(Hired, "Analyst", "Sales", null)], await HistoryAsync(hr, ana.Id));
    }

    [Fact]
    public async Task Someone_not_hired_yet_only_has_the_start_corrected()
    {
        var hr = await HrAsync();
        var start = Today.AddMonths(1);
        var ana = await CreateAsync(hr, Person(hr, "Ana") with { HireDate = start });

        var response = await SaveAsync(hr, ana.Id, Person(hr, "Ana") with { HireDate = start, PositionId = hr.OtherPositionId });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([new EmployeeHistoryEntry(start, "Seller", "Sales", null)], await HistoryAsync(hr, ana.Id));
    }

    [Fact]
    public async Task Today_is_the_day_of_the_company_and_names_are_those_of_the_moment()
    {
        var hr = await HrAsync();
        var ana = await CreateAsync(hr, Person(hr, "Ana"));
        // Fourteen hours ahead of UTC, so its day often differs from the one of the server.
        await using (var context = database.CreateAppContext(hr.Company.Id))
        {
            await context.Database.ExecuteSqlAsync($"UPDATE companies SET time_zone = 'Pacific/Kiritimati'");
        }

        await SaveAsync(hr, ana.Id, Person(hr, "Ana") with { PositionId = hr.OtherPositionId });
        await using (var context = database.CreateAppContext(hr.Company.Id))
        {
            await context.Database.ExecuteSqlAsync($"UPDATE positions SET name = 'Renamed' WHERE id = {hr.OtherPositionId}");
        }

        var history = await HistoryAsync(hr, ana.Id);

        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow.AddHours(14)), history[0].EffectiveFrom);
        // The same day the form offers.
        Assert.Equal(history[0].EffectiveFrom, (await ReadAsync(hr, ana.Id)).Today);
        Assert.Equal(["Seller", "Analyst"], history.Select(entry => entry.PositionName));
    }

    [Fact]
    public async Task The_history_of_another_company_is_as_missing_as_one_that_does_not_exist()
    {
        var hr = await HrAsync();
        var other = await HrAsync();
        var foreign = await CreateAsync(other, other.NewEmployee());

        foreach (var id in new[] { foreign.Id, Guid.NewGuid() })
        {
            var response = await hr.Client.GetAsync($"{Path}/{id}/history");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal(EmployeeProblem.NotFoundTitle, await TitleAsync(response));
        }
    }

    private static EmployeeRequest Person(Hr hr, string name) => hr.NewEmployee() with
    {
        FirstName = name,
        DocumentNumber = $"DOC-{name}",
        WorkEmail = $"{name.ToLowerInvariant()}@andina.example",
    };

    private static async Task<EmployeeResponse> ReadAsync(Hr hr, Guid id) =>
        (await hr.Client.GetFromJsonAsync<EmployeeResponse>($"{Path}/{id}"))!;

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

    // ---- Search

    [Fact]
    public async Task The_list_is_paged_by_20_ordered_by_last_and_first_name_with_the_total()
    {
        var hr = await HrAsync();
        // 21 with the same last name, so the first name decides, and one that goes before them all.
        await SeedAsync(hr, [.. Enumerable.Range(1, 21).Select(index => ($"N{index:00}", "perez")), ("Zoe", "Alvarez")]);

        var first = await SearchAsync(hr, "");
        var second = await SearchAsync(hr, "?page=2");
        var beyond = await SearchAsync(hr, $"?page={int.MaxValue}");

        Assert.Equal((22, 1, 20), (first.Total, first.Page, first.PageSize));
        Assert.Equal(20, first.Items.Count);
        Assert.Equal(("Alvarez", "N01"), (first.Items[0].LastName, first.Items[1].FirstName));
        Assert.Equal(["N20", "N21"], second.Items.Select(item => item.FirstName));
        Assert.Equal((22, 2), (second.Total, second.Page));
        Assert.Empty(beyond.Items);
        Assert.Equal(22, (await SearchAsync(hr, "?page=0")).Total);
    }

    [Fact]
    public async Task Each_result_carries_what_the_list_shows_and_no_more()
    {
        var hr = await HrAsync();
        var created = await CreateAsync(hr, hr.NewEmployee() with { Phone = "300", Address = "Calle 1" });

        var json = await hr.Client.GetStringAsync(Path);

        Assert.Equal(
            new EmployeeSummary(created.Id, "Ana", "Restrepo", "ana@andina.example", "Analyst", "Sales", created.DepartmentId!.Value),
            (await SearchAsync(hr, "")).Items.Single());
        Assert.DoesNotContain("AB-123", json);
        Assert.DoesNotContain("Calle 1", json);
    }

    [Theory]
    [InlineData("an", new[] { "Ana", "Juan" })]
    [InlineData("  GÓMEZ ", new[] { "Juan" })]
    [InlineData("ana res", new[] { "Ana" })]
    // An accent typed as a separate mark.
    [InlineData("go\u0301mez", new[] { "Juan" })]
    [InlineData("gomez", new[] { "Juan" })]
    [InlineData("RÉSTREPO", new[] { "Ana" })]
    [InlineData("%", new string[0])]
    [InlineData("_", new string[0])]
    [InlineData("a\tn", new string[0])]
    [InlineData("a\uFFFE", new string[0])]
    [InlineData("\u0301", new string[0])]
    public async Task The_name_filter_matches_part_of_the_name_as_typed(string typed, string[] expected)
    {
        var hr = await HrAsync();
        await SeedAsync(hr, ("Ana", "Restrepo"), ("Juan", "Gómez"), ("Luis", "Diaz"));

        var result = await SearchAsync(hr, $"?name={Uri.EscapeDataString(typed)}");

        Assert.Equal(expected.Order(), result.Items.Select(item => item.FirstName).Order());
        Assert.Equal(expected.Length, result.Total);
    }

    [Fact]
    public async Task The_filters_combine()
    {
        var hr = await HrAsync();
        await CreateAsync(hr, hr.NewEmployee());
        await CreateAsync(hr, hr.NewEmployee() with
        {
            FirstName = "Andrea",
            DocumentNumber = "CD-9",
            WorkEmail = "andrea@andina.example",
            PositionId = hr.OtherPositionId,
        });

        Assert.Equal(2, (await SearchAsync(hr, $"?name=an&departmentId={hr.DepartmentId}")).Total);
        Assert.Equal("Andrea", (await SearchAsync(hr, $"?name=an&positionId={hr.OtherPositionId}")).Items.Single().FirstName);
        Assert.Empty((await SearchAsync(hr, $"?name=andrea&positionId={hr.PositionId}")).Items);
        Assert.Empty((await SearchAsync(hr, $"?departmentId={Guid.NewGuid()}")).Items);
    }

    [Fact]
    public async Task Only_the_company_employees_are_found_even_asking_for_another_company_data()
    {
        var hr = await HrAsync();
        var other = await HrAsync();
        await CreateAsync(other, other.NewEmployee());

        Assert.Equal(0, (await SearchAsync(hr, "")).Total);
        Assert.Equal(0, (await SearchAsync(hr, $"?departmentId={other.DepartmentId}&positionId={other.PositionId}")).Total);
    }

    [Fact]
    public async Task A_search_over_5000_employees_answers_in_under_2_seconds()
    {
        var hr = await HrAsync();
        await SeedAsync(hr, [.. Enumerable.Range(1, 5000).Select(index => ($"Name{index}", $"Last{index % 100}"))]);
        // The first request warms up the application, which is not what is measured.
        await SearchAsync(hr, "");

        var clock = Stopwatch.StartNew();
        var result = await SearchAsync(hr, $"?name=name&departmentId={hr.DepartmentId}&positionId={hr.PositionId}&page=200");
        clock.Stop();
        output.WriteLine($"Search over 5000 employees: {clock.ElapsedMilliseconds} ms");

        Assert.Equal((5000, 20), (result.Total, result.Items.Count));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2), $"It took {clock.ElapsedMilliseconds} ms.");
    }

    private static async Task<EmployeeListResponse> SearchAsync(Hr hr, string query) =>
        (await hr.Client.GetFromJsonAsync<EmployeeListResponse>(Path + query))!;

    // Written straight to the database: the API is not what is under test while filling it.
    private async Task SeedAsync(Hr hr, params (string FirstName, string LastName)[] people)
    {
        await using var context = database.CreateAppContext(hr.Company.Id);
        context.Employees.AddRange(people.Select((person, index) => Employee.Create(
            hr.Company.Id,
            new EmployeeDetails(
                person.FirstName, person.LastName, hr.DocumentTypeId, $"S-{index}", $"s{index}@andina.example",
                new DateOnly(2026, 1, 1), hr.PositionId, hr.DepartmentId),
            Now)));
        await context.SaveChangesAsync();
    }

    // ---- What an employee uses

    [Fact]
    public async Task A_department_or_position_with_employees_cannot_be_deleted()
    {
        var hr = await HrAsync();
        await CreateAsync(hr, hr.NewEmployee());

        var department = await hr.Client.DeleteAsync($"/departments/{hr.DepartmentId}");
        var position = await hr.Client.DeleteAsync($"/positions/{hr.PositionId}");
        var unused = await hr.Client.DeleteAsync($"/positions/{hr.OtherPositionId}");

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict), (department.StatusCode, position.StatusCode));
        Assert.Equal(DepartmentProblem.InUseTitle, await TitleAsync(department));
        Assert.Equal(PositionProblem.InUseTitle, await TitleAsync(position));
        Assert.Equal(HttpStatusCode.NoContent, unused.StatusCode);
        await using var context = database.CreateAppContext(hr.Company.Id);
        Assert.Equal(1, await context.Departments.CountAsync());
        Assert.Equal(1, await context.Positions.CountAsync());
    }

    [Fact]
    public async Task A_document_type_with_employees_cannot_be_deleted_and_nothing_is_recorded()
    {
        var hr = await HrAsync();
        await CreateAsync(hr, hr.NewEmployee());
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, hr.Company);
        var recorded = (await EntriesAsync(hr.Company)).Count;

        var response = await admin.DeleteAsync($"/identity-document-types/{hr.DocumentTypeId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(DocumentTypeProblem.InUseTitle, await TitleAsync(response));
        Assert.Equal(recorded, (await EntriesAsync(hr.Company)).Count);
        await using var context = database.CreateAppContext(hr.Company.Id);
        Assert.Equal(1, await context.IdentityDocumentTypes.CountAsync());
    }

    [Fact]
    public async Task Accented_last_and_first_names_are_listed_in_alphabetical_order()
    {
        var hr = await HrAsync();
        await SeedAsync(hr, ("Ana", "Zapata"), ("Ana", "Álvarez"), ("Zoe", "benítez"), ("Óscar", "benítez"), ("Ana", "Ñáñez"), ("Ana", "Naranjo"));

        var result = await SearchAsync(hr, "");

        Assert.Equal(
            ["Álvarez Ana", "benítez Óscar", "benítez Zoe", "Naranjo Ana", "Ñáñez Ana", "Zapata Ana"],
            result.Items.Select(item => $"{item.LastName} {item.FirstName}"));
    }

    [Fact]
    public async Task A_value_that_cannot_be_read_names_its_field_like_a_missing_one()
    {
        var hr = await HrAsync();
        var json = """
            {"firstName":"Ana","lastName":"Restrepo","documentNumber":"AB-123","workEmail":"ana@andina.example",
             "documentTypeId":5,"hireDate":"2026-02-30","positionId":"","departmentId":{"id":"nested"}}
            """;

        var response = await hr.Client.PostAsync(Path, new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Equal(EmployeeProblem.InvalidTitle, problem!.Title);
        Assert.Equal(
            [EmployeeFields.Department, EmployeeFields.DocumentType, EmployeeFields.HireDate, EmployeeFields.Position],
            problem.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_invisible_character_does_not_make_a_second_document()
    {
        var hr = await HrAsync();
        await CreateAsync(hr, hr.NewEmployee());

        var response = await hr.Client.PostAsJsonAsync(
            Path, hr.NewEmployee() with { DocumentNumber = "AB\u200B-123", WorkEmail = "other@andina.example" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(EmployeeProblem.DuplicateDocumentTitle, await TitleAsync(response));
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
        var listed = await client.GetAsync(Path);
        var history = await client.GetAsync($"{Path}/{Guid.NewGuid()}/history");

        Assert.All([created, read, edited, listed, history], response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));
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
            "Ana", "Restrepo", DocumentTypeId, "AB-123", "ana@andina.example", new DateOnly(2026, 3, 1), PositionId, DepartmentId, Version: 1);
    }

    private sealed record TokenResponse(string AccessToken);
}

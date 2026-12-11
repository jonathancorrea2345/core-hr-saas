using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CoreHr.Api.IntegrationTests.Mail;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Application.Mail;
using CoreHr.Contracts.Authentication;
using CoreHr.Contracts.Employees;
using CoreHr.Contracts.Users;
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
using Npgsql;

namespace CoreHr.Api.IntegrationTests;

/// <summary>HR removes for good whatever identifies an employee who left.</summary>
public sealed class EmployeeAnonymizationEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly LeftOn = new(2026, 6, 1);
    private static readonly byte[] Photo = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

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
    public async Task Nothing_that_identifies_the_person_can_be_read_afterwards()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Anastasia", request => request with
        {
            Phone = "300 111 2222",
            PersonalEmail = "anastasia.home@example.com",
            Address = "Calle Secreta 1",
        });
        var own = await SignedInAsync(AccountRole.Employee, company.Company, ana.Id, ana.WorkEmail);
        Assert.Equal(HttpStatusCode.NoContent, (await UploadAsync(own.Client)).StatusCode);
        var version = await TerminateAsync(company, ana);

        var response = await AnonymizeAsync(company.Hr, ana.Id, version);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var export = await company.Hr.GetStringAsync($"/employees/{ana.Id}/data-export");
        var record = await company.Hr.GetStringAsync($"/employees/{ana.Id}");
        foreach (var old in new[] { "Anastasia", ana.DocumentNumber, ana.WorkEmail, "300 111 2222", "anastasia.home", "Secreta" })
        {
            Assert.DoesNotContain(old, export, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(old, record, StringComparison.OrdinalIgnoreCase);
        }

        var file = await company.Hr.GetFromJsonAsync<PersonalDataExport>($"/employees/{ana.Id}/data-export");
        Assert.Equal(("Anonymized", "employee", null, null), (file!.FirstName, file.LastName, file.Photo, file.Phone));
        var found = await company.Hr.GetFromJsonAsync<EmployeeListResponse>("/employees?status=terminated&name=Anastasia");
        Assert.Equal(0, found!.Total);
    }

    [Fact]
    public async Task The_record_says_whether_it_was_anonymized()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var version = await TerminateAsync(company, ana);

        var before = await company.Hr.GetFromJsonAsync<EmployeeResponse>($"/employees/{ana.Id}");
        await AnonymizeAsync(company.Hr, ana.Id, version);
        var after = await company.Hr.GetFromJsonAsync<EmployeeResponse>($"/employees/{ana.Id}");

        Assert.False(before!.IsAnonymized);
        Assert.True(after!.IsAnonymized);
    }

    [Fact]
    public async Task The_name_that_replaces_theirs_is_in_the_language_of_the_company()
    {
        var company = await CompanyAsync("es");
        var ana = await HireAsync(company, "Ana");
        var version = await TerminateAsync(company, ana);

        await AnonymizeAsync(company.Hr, ana.Id, version);
        var record = await company.Hr.GetFromJsonAsync<EmployeeResponse>($"/employees/{ana.Id}");

        Assert.Equal(("Empleado", "anonimizado"), (record!.FirstName, record.LastName));
    }

    [Fact]
    public async Task The_document_and_the_work_email_are_free_for_someone_else()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        await AnonymizeAsync(company.Hr, ana.Id, await TerminateAsync(company, ana));

        var again = await company.Hr.PostAsJsonAsync("/employees", new EmployeeRequest(
            "Another", "Person", company.DocumentTypeId, ana.DocumentNumber, ana.WorkEmail, new DateOnly(2026, 7, 1),
            company.PositionId, company.DepartmentId));

        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
    }

    [Fact]
    public async Task The_history_stays_and_the_reports_of_before_show_the_generic_name()
    {
        var company = await CompanyAsync();
        var boss = await HireAsync(company, "Berta");
        var ana = await HireAsync(company, "Ana", request => request with { ManagerEmail = boss.WorkEmail });
        var left = await company.Hr.PostAsJsonAsync(
            $"/employees/{boss.Id}/termination", new TerminationRequest(LeftOn, "dismissal", boss.Version, await OtherBossAsync(company)));
        Assert.True(left.IsSuccessStatusCode, await left.Content.ReadAsStringAsync());
        var before = await HistoryAsync(company, boss.Id);

        await AnonymizeAsync(company.Hr, boss.Id, boss.Version + 1);

        Assert.Equal(before, await HistoryAsync(company, boss.Id));
        Assert.Contains(await HistoryAsync(company, ana.Id), entry => entry.ManagerName == "Anonymized employee");
        var file = await company.Hr.GetFromJsonAsync<PersonalDataExport>($"/employees/{boss.Id}/data-export");
        Assert.Equal([new ExportedTermination(LeftOn, "dismissal", null)], file!.Terminations);
    }

    [Fact]
    public async Task Someone_active_is_not_anonymized()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");

        var response = await AnonymizeAsync(company.Hr, ana.Id, ana.Version);

        await AssertConflictAsync(response, EmployeeProblem.NotTerminatedTitle);
        Assert.Equal("Ana", (await company.Hr.GetFromJsonAsync<EmployeeResponse>($"/employees/{ana.Id}"))!.FirstName);
        Assert.Empty(await EntriesAsync(company, AuditEntry.EmployeeAnonymized));
    }

    [Fact]
    public async Task Nobody_is_anonymized_twice()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var version = await TerminateAsync(company, ana);
        await AnonymizeAsync(company.Hr, ana.Id, version);

        var again = await AnonymizeAsync(company.Hr, ana.Id, version + 1);

        await AssertConflictAsync(again, EmployeeProblem.AnonymizedTitle);
        Assert.Single(await EntriesAsync(company, AuditEntry.EmployeeAnonymized));
    }

    [Fact]
    public async Task An_older_version_is_a_conflict_and_a_missing_one_is_refused()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        await TerminateAsync(company, ana);

        var stale = await AnonymizeAsync(company.Hr, ana.Id, ana.Version);
        var missing = await company.Hr.PostAsJsonAsync($"/employees/{ana.Id}/anonymization", new AnonymizationRequest(null));

        await AssertConflictAsync(stale, EmployeeProblem.StaleTitle);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("Ana", (await company.Hr.GetFromJsonAsync<EmployeeResponse>($"/employees/{ana.Id}"))!.FirstName);
    }

    [Theory]
    [InlineData(AccountRole.CompanyAdmin)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Employee)]
    [InlineData(AccountRole.PlatformAdmin)]
    public async Task Only_HR_anonymizes(AccountRole role)
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var version = await TerminateAsync(company, ana);
        var platform = role == AccountRole.PlatformAdmin;
        var account = await SignedInAsync(role, platform ? null : company.Company, null);

        var response = await AnonymizeAsync(account.Client, ana.Id, version);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await EntriesAsync(company, AuditEntry.EmployeeAnonymized));
    }

    [Fact]
    public async Task An_employee_of_another_company_is_not_found_and_stays_as_it_was()
    {
        var company = await CompanyAsync();
        var other = await CompanyAsync();
        var ana = await HireAsync(other, "Ana");
        var version = await TerminateAsync(other, ana);

        var response = await AnonymizeAsync(company.Hr, ana.Id, version);
        var anonymous = await AnonymizeAsync(_api.CreateClient(), ana.Id, version);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.Unauthorized), (response.StatusCode, anonymous.StatusCode));
        Assert.Equal("Ana", (await other.Hr.GetFromJsonAsync<EmployeeResponse>($"/employees/{ana.Id}"))!.FirstName);
    }

    [Fact]
    public async Task The_account_stops_working_and_its_email_can_be_invited_again()
    {
        var company = await CompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company.Company, null);
        var ana = await HireAsync(company, "Ana");
        var own = await SignedInAsync(AccountRole.Employee, company.Company, ana.Id, ana.WorkEmail);

        await AnonymizeAsync(company.Hr, ana.Id, await TerminateAsync(company, ana));

        Assert.Equal(HttpStatusCode.Unauthorized, (await own.Client.GetAsync("/auth/me")).StatusCode);
        var login = await _api.CreateClient().PostAsJsonAsync("/auth/login", new LoginRequest(ana.WorkEmail, Password));
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        var account = await AccountAsync(company, own.Id);
        Assert.Equal($"anon-{own.Id:N}@anonymized.invalid", account.Email);
        Assert.Equal(account.Email, account.UserName);
        Assert.Equal((null, true), (account.PasswordHash, account.IsDeactivated));
        var invitation = await admin.Client.PostAsJsonAsync("/users/invitations", new InviteUserRequest(ana.WorkEmail, "Employee"));
        Assert.True(invitation.IsSuccessStatusCode, await invitation.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Inviting_the_address_that_replaced_theirs_does_not_tie_the_account_to_them()
    {
        var company = await CompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company.Company, null);
        var ana = await HireAsync(company, "Ana");
        await AnonymizeAsync(company.Hr, ana.Id, await TerminateAsync(company, ana));
        var replaced = (await company.Hr.GetFromJsonAsync<EmployeeResponse>($"/employees/{ana.Id}"))!.WorkEmail;

        var invitation = await admin.Client.PostAsJsonAsync("/users/invitations", new InviteUserRequest(replaced, "Employee"));

        Assert.True(invitation.IsSuccessStatusCode, await invitation.Content.ReadAsStringAsync());
        await using var context = database.CreateAppContext(company.Company.Id);
        Assert.Null((await context.Accounts.SingleAsync(account => account.Email == replaced)).EmployeeId);
    }

    [Fact]
    public async Task Both_accounts_of_the_person_are_closed_and_each_deactivation_is_recorded()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var linked = await SignedInAsync(AccountRole.Employee, company.Company, ana.Id);
        var unlinked = await SignedInAsync(AccountRole.Manager, company.Company, null, ana.WorkEmail);

        var response = await AnonymizeAsync(company.Hr, ana.Id, await TerminateAsync(company, ana));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        foreach (var id in new[] { linked.Id, unlinked.Id })
        {
            var account = await AccountAsync(company, id);
            Assert.Equal(($"anon-{id:N}@anonymized.invalid", true), (account.Email, account.IsDeactivated));
        }

        Assert.Equal(
            new[] { linked.Id.ToString(), unlinked.Id.ToString() }.Order(),
            (await EntriesAsync(company, AuditEntry.AccountDeactivated)).Select(entry => entry.Field!).Order());
    }

    [Fact]
    public async Task An_account_already_deactivated_loses_its_email_too()
    {
        var company = await CompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company.Company, null);
        var ana = await HireAsync(company, "Ana");
        var own = await SignedInAsync(AccountRole.Employee, company.Company, ana.Id, ana.WorkEmail);
        Assert.True((await admin.Client.PostAsync($"/users/{own.Id}/deactivation", null)).IsSuccessStatusCode);

        var response = await AnonymizeAsync(company.Hr, ana.Id, await TerminateAsync(company, ana));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal($"anon-{own.Id:N}@anonymized.invalid", (await AccountAsync(company, own.Id)).Email);
        Assert.Single(await EntriesAsync(company, AuditEntry.AccountDeactivated));
    }

    [Fact]
    public async Task The_account_of_someone_else_is_not_touched_even_with_their_work_email()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var bob = await HireAsync(company, "Bob");
        var bobs = await SignedInAsync(AccountRole.Employee, company.Company, bob.Id, ana.WorkEmail);

        await AnonymizeAsync(company.Hr, ana.Id, await TerminateAsync(company, ana));

        var account = await AccountAsync(company, bobs.Id);
        Assert.Equal((ana.WorkEmail, false), (account.Email, account.IsDeactivated));
        Assert.Equal(HttpStatusCode.OK, (await bobs.Client.GetAsync("/auth/me")).StatusCode);
    }

    [Theory]
    [InlineData(AccountRole.Hr)]
    [InlineData(AccountRole.CompanyAdmin)]
    public async Task Whoever_has_an_active_HR_or_admin_account_waits_for_the_admin_to_deactivate_it(AccountRole role)
    {
        var company = await CompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company.Company, null);
        var ana = await HireAsync(company, "Ana");
        var own = await SignedInAsync(role, company.Company, ana.Id, ana.WorkEmail);
        var version = await TerminateAsync(company, ana);

        var refused = await AnonymizeAsync(company.Hr, ana.Id, version);

        await AssertConflictAsync(refused, EmployeeProblem.PrivilegedAccountTitle);
        Assert.Equal("Ana", (await company.Hr.GetFromJsonAsync<EmployeeResponse>($"/employees/{ana.Id}"))!.FirstName);
        Assert.Equal((ana.WorkEmail, false), await EmailAndStateAsync(company, own.Id));

        Assert.True((await admin.Client.PostAsync($"/users/{own.Id}/deactivation", null)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AnonymizeAsync(company.Hr, ana.Id, version)).StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    public async Task Who_was_anonymized_cannot_be_rehired_or_edited(int daysAfterLeaving)
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var version = await TerminateAsync(company, ana);
        await AnonymizeAsync(company.Hr, ana.Id, version);

        var rehire = await company.Hr.PostAsJsonAsync($"/employees/{ana.Id}/rehire", new RehireRequest(
            LeftOn.AddDays(daysAfterLeaving), company.PositionId, company.DepartmentId, Version: version + 1));
        var edit = await company.Hr.PutAsJsonAsync($"/employees/{ana.Id}", new EmployeeRequest(
            "Ana", "Perez", company.DocumentTypeId, ana.DocumentNumber, ana.WorkEmail, ana.HireDate,
            company.PositionId, company.DepartmentId, Version: version + 1));

        await AssertConflictAsync(rehire, EmployeeProblem.AnonymizedTitle);
        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
    }

    [Fact]
    public async Task It_is_recorded_with_who_did_it_and_of_whom_and_none_of_the_data()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");

        await AnonymizeAsync(company.Hr, ana.Id, await TerminateAsync(company, ana));

        var entry = Assert.Single(await EntriesAsync(company, AuditEntry.EmployeeAnonymized));
        Assert.Equal(ana.Id, entry.SubjectId);
        Assert.NotEqual(Guid.Empty, entry.AccountId);
        Assert.Equal((null, null, null), (entry.Field, entry.OldValue, entry.NewValue));
    }

    [Fact]
    public async Task When_something_fails_nothing_changes()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var own = await SignedInAsync(AccountRole.Employee, company.Company, ana.Id, ana.WorkEmail);
        await UploadAsync(own.Client);
        var version = await TerminateAsync(company, ana);
        // The last thing saved is the audit entry: refusing it must undo everything before.
        var name = $"refuse_{ana.Id:N}";
        await ExecuteAsAdminAsync(
            $"""
            CREATE FUNCTION {name}() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN RAISE EXCEPTION ''refused''; END';
            CREATE TRIGGER {name} BEFORE INSERT ON audit_entries FOR EACH ROW
                WHEN (NEW.action = 'employee.anonymized' AND NEW.subject_id = '{ana.Id}') EXECUTE FUNCTION {name}();
            """);

        // The test server hands an unhandled error to the caller instead of answering 500.
        await Assert.ThrowsAnyAsync<Exception>(async () =>
            (await AnonymizeAsync(company.Hr, ana.Id, version)).EnsureSuccessStatusCode());

        var file = await company.Hr.GetFromJsonAsync<PersonalDataExport>($"/employees/{ana.Id}/data-export");
        Assert.Equal(("Ana", ana.WorkEmail), (file!.FirstName, file.WorkEmail));
        Assert.NotNull(file.Photo);
        Assert.Equal((ana.WorkEmail, false), await EmailAndStateAsync(company, own.Id));
    }

    [Fact]
    public async Task Of_an_anonymization_and_a_rehire_at_once_only_one_happens()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var version = await TerminateAsync(company, ana);

        var responses = await Task.WhenAll(
            AnonymizeAsync(company.Hr, ana.Id, version),
            company.Hr.PostAsJsonAsync($"/employees/{ana.Id}/rehire", new RehireRequest(
                LeftOn.AddDays(1), company.PositionId, company.DepartmentId, Version: version)));

        Assert.Equal(
            [HttpStatusCode.NoContent, HttpStatusCode.Conflict],
            responses.Select(response => response.StatusCode).Order());
    }

    [Fact]
    public async Task A_photo_sent_while_the_person_is_anonymized_is_not_kept()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var own = await SignedInAsync(AccountRole.Employee, company.Company, ana.Id);
        var version = await TerminateAsync(company, ana);

        // Holding the lock of the employee puts both requests in line: first the anonymization, then the upload.
        var (anonymization, upload) = await InLineAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended('{ana.Id}', 0))",
            () => AnonymizeAsync(company.Hr, ana.Id, version),
            () => UploadAsync(own.Client));

        Assert.Equal(HttpStatusCode.NoContent, anonymization.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, upload.StatusCode);
        await using var context = database.CreateAppContext(company.Company.Id);
        Assert.False(await context.EmployeePhotos.AnyAsync(photo => photo.EmployeeId == ana.Id));
    }

    [Fact]
    public async Task An_invitation_sent_while_the_person_is_anonymized_is_not_tied_to_them()
    {
        var company = await CompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company.Company, null);
        var ana = await HireAsync(company, "Ana");
        var version = await TerminateAsync(company, ana);

        // Holding the company puts both requests in line: first the anonymization, then the invitation.
        var (anonymization, invitation) = await InLineAsync(
            $"SELECT 1 FROM companies WHERE id = '{company.Company.Id}' FOR NO KEY UPDATE",
            () => AnonymizeAsync(company.Hr, ana.Id, version),
            () => admin.Client.PostAsJsonAsync("/users/invitations", new InviteUserRequest(ana.WorkEmail, "Employee")));

        Assert.Equal(HttpStatusCode.NoContent, anonymization.StatusCode);
        Assert.True(invitation.IsSuccessStatusCode);
        await using var context = database.CreateAppContext(company.Company.Id);
        var invited = await context.Accounts.SingleAsync(account => account.Email == ana.WorkEmail);
        Assert.Null(invited.EmployeeId);
    }

    // Runs two requests while a lock is held, each one started only once the one before is waiting, then lets go.
    private async Task<(HttpResponseMessage First, HttpResponseMessage Second)> InLineAsync(
        string takeLock, Func<Task<HttpResponseMessage>> first, Func<Task<HttpResponseMessage>> second)
    {
        await using var holder = new NpgsqlConnection(database.AdminConnectionString);
        await holder.OpenAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await using (var command = new NpgsqlCommand(takeLock, holder, transaction))
        {
            await command.ExecuteNonQueryAsync();
        }

        var one = first();
        await WaitingAsync(1, one);
        var two = second();
        await WaitingAsync(2, two);
        await transaction.CommitAsync();

        return (await one, await two);
    }

    // Until that many requests wait for a lock; a request that finishes instead did not wait.
    private async Task WaitingAsync(int count, Task<HttpResponseMessage> latest)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        for (var attempt = 0; attempt < 200; attempt++)
        {
            Assert.False(latest.IsCompleted, "The request did not wait for the lock.");
            await using var command = new NpgsqlCommand(
                "SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND datname = current_database()", connection);
            if ((long)(await command.ExecuteScalarAsync())! >= count)
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail("The requests never waited for the lock.");
    }

    private async Task ExecuteAsAdminAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static Task<HttpResponseMessage> AnonymizeAsync(HttpClient client, Guid employeeId, int version) =>
        client.PostAsJsonAsync($"/employees/{employeeId}/anonymization", new AnonymizationRequest(version));

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client)
    {
        var content = new ByteArrayContent(Photo);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");

        return client.PutAsync("/me/photo", content);
    }

    private static async Task AssertConflictAsync(HttpResponseMessage response, string title)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(title, (await response.Content.ReadFromJsonAsync<ProblemDetails>())?.Title);
    }

    private static async Task<List<EmployeeHistoryEntry>> HistoryAsync(Tenant company, Guid employeeId)
    {
        var entries = (await company.Hr.GetFromJsonAsync<List<EmployeeHistoryEntry>>($"/employees/{employeeId}/history"))!;

        return entries;
    }

    private async Task<string> OtherBossAsync(Tenant company) => (await HireAsync(company, "Carla")).WorkEmail;

    private async Task<Account> AccountAsync(Tenant company, Guid accountId)
    {
        await using var context = database.CreateAppContext(company.Company.Id);

        return await context.Accounts.SingleAsync(account => account.Id == accountId);
    }

    private async Task<(string?, bool)> EmailAndStateAsync(Tenant company, Guid accountId)
    {
        var account = await AccountAsync(company, accountId);

        return (account.Email, account.IsDeactivated);
    }

    private async Task<List<AuditEntry>> EntriesAsync(Tenant company, string action)
    {
        await using var context = database.CreateAppContext(company.Company.Id);

        return await context.AuditEntries.Where(entry => entry.Action == action).ToListAsync();
    }

    private async Task<int> TerminateAsync(Tenant company, EmployeeResponse employee)
    {
        var response = await company.Hr.PostAsJsonAsync(
            $"/employees/{employee.Id}/termination", new TerminationRequest(LeftOn, "resignation", employee.Version));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());

        return employee.Version + 1;
    }

    private async Task<EmployeeResponse> HireAsync(Tenant company, string name, Func<EmployeeRequest, EmployeeRequest>? change = null)
    {
        var number = Interlocked.Increment(ref _number);
        var request = new EmployeeRequest(
            name, "Perez", company.DocumentTypeId, $"D{number}-{_key[..10]}", $"{name.ToLowerInvariant()}{number}-{_key}@andina.example",
            new DateOnly(2026, 3, 1), company.PositionId, company.DepartmentId, Version: 1);
        var response = await company.Hr.PostAsJsonAsync("/employees", change?.Invoke(request) ?? request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<EmployeeResponse>())!;
    }

    private async Task<Tenant> CompanyAsync(string language = "en")
    {
        var company = Company.Create($"anon-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", language, Now);
        var department = Department.Create(company.Id, "Sales", Now);
        var position = Position.Create(company.Id, "Analyst", Now);
        var type = IdentityDocumentType.Create(company.Id, "Passport", Now);
        await using (var context = database.CreateAppContext(company.Id))
        {
            context.AddRange(company, department, position, type);
            await context.SaveChangesAsync();
        }

        var hr = await SignedInAsync(AccountRole.Hr, company, null);

        return new Tenant(company, hr.Client, type.Id, position.Id, department.Id);
    }

    // The account is tied to its employee as an invitation would have done.
    private async Task<(HttpClient Client, Guid Id)> SignedInAsync(AccountRole role, Company? company, Guid? employeeId, string? email = null)
    {
        email ??= $"user-{Guid.NewGuid():N}@example.com";
        Guid accountId;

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
            accountId = account.Id;
        }

        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return (client, accountId);
    }

    private sealed record Tenant(Company Company, HttpClient Hr, Guid DocumentTypeId, Guid PositionId, Guid DepartmentId);

    private sealed record TokenResponse(string AccessToken);
}

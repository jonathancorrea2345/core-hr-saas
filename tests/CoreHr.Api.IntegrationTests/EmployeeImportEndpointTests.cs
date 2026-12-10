using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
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
using CoreHr.Infrastructure.Employees;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Api.IntegrationTests;

/// <summary>HR imports employees from a CSV: every row is created, or none is.</summary>
public sealed class EmployeeImportEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Path = "/employees/import";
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

    [Fact]
    public async Task A_valid_file_creates_every_employee_with_its_history_and_audit()
    {
        var company = await CompanyAsync();

        var response = await ImportAsync(company.Hr, Row(1), Row(2), Row(3));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, (await response.Content.ReadFromJsonAsync<EmployeeImportResponse>())!.Imported);
        await using var context = database.CreateAppContext(company.Id);
        var employees = await context.Employees.OrderBy(employee => employee.WorkEmail).ToListAsync();
        Assert.Equal([Email(1), Email(2), Email(3)], employees.Select(employee => employee.WorkEmail));
        Assert.All(employees, employee => Assert.Equal(
            (company.PositionId, company.DepartmentId, company.DocumentTypeId, new DateOnly(2026, 3, 1)),
            (employee.PositionId!.Value, employee.DepartmentId!.Value, employee.DocumentTypeId, employee.HireDate)));
        var history = await context.EmployeeAssignments.ToListAsync();
        Assert.Equal(employees.Select(employee => employee.Id).Order(), history.Select(entry => entry.EmployeeId).Order());
        Assert.All(history, entry => Assert.Equal(("Analyst", "Sales"), (entry.PositionName, entry.DepartmentPath)));
        var audit = await context.AuditEntries.Where(entry => entry.Action == AuditEntry.EmployeeCreated).ToListAsync();
        Assert.Equal(employees.Select(employee => employee.Id).Order(), audit.Select(entry => entry.SubjectId!.Value).Distinct().Order());
        Assert.All(audit, entry => Assert.Equal(company.HrAccountId, entry.AccountId));
    }

    [Fact]
    public async Task Positions_departments_and_document_types_are_named_ignoring_case_and_accents()
    {
        var company = await CompanyAsync();

        var response = await ImportAsync(
            company.Hr, Row(1, documentType: "PASSPORT", position: "analyst", department: " Sáles "));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Optional_columns_are_kept_when_written()
    {
        var company = await CompanyAsync();

        var response = await ImportAsync(
            company.Hr, Row(1, phone: "300 111 2233", personalEmail: "ana@home.example", address: "\"Calle 1, piso 2\""));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var context = database.CreateAppContext(company.Id);
        var employee = await context.Employees.SingleAsync();
        Assert.Equal(
            ("300 111 2233", "ana@home.example", "Calle 1, piso 2"), (employee.Phone, employee.PersonalEmail, employee.Address));
    }

    [Fact]
    public async Task One_bad_row_imports_nothing()
    {
        var company = await CompanyAsync();

        var response = await ImportAsync(company.Hr, Row(1), Row(2), Row(3, email: "not-an-email"), Row(4), Row(5));

        await AssertRejectedAsync(response, new EmployeeImportRowError(4, "work_email", "invalid"));
        await AssertNothingImportedAsync(company);
    }

    [Fact]
    public async Task Every_error_of_the_file_is_listed_by_row()
    {
        var company = await CompanyAsync();

        var response = await ImportAsync(
            company.Hr,
            Row(1, hireDate: "01/03/2026"),
            Row(2),
            Row(3, firstName: "", documentNumber: "", phone: new string('9', 31), personalEmail: "nope"),
            Row(4, documentType: "", position: "", department: ""));

        await AssertRejectedAsync(
            response,
            new(2, "hire_date", "invalid"),
            new(4, "first_name", "invalid"),
            new(4, "document_number", "invalid"),
            new(4, "phone", "invalid"),
            new(4, "personal_email", "invalid"),
            new(5, "document_type", "invalid"),
            new(5, "position", "invalid"),
            new(5, "department", "invalid"));
    }

    [Fact]
    public async Task A_name_the_company_does_not_have_is_an_error_of_the_row()
    {
        var company = await CompanyAsync();

        var response = await ImportAsync(company.Hr, Row(1, documentType: "Visa", position: "Pilot", department: "Space"));

        await AssertRejectedAsync(
            response,
            new(2, "document_type", "unknown"),
            new(2, "position", "unknown"),
            new(2, "department", "unknown"));
        await AssertNothingImportedAsync(company);
    }

    [Fact]
    public async Task A_department_name_held_by_two_departments_is_ambiguous()
    {
        var company = await CompanyAsync();
        await using (var context = database.CreateAppContext(company.Id))
        {
            var north = Department.Create(company.Id, "North", Now);
            var south = Department.Create(company.Id, "South", Now);
            context.AddRange(north, south, Department.Create(company.Id, "Support", Now, north), Department.Create(company.Id, "Support", Now, south));
            await context.SaveChangesAsync();
        }

        var response = await ImportAsync(company.Hr, Row(1, department: "support"));

        await AssertRejectedAsync(response, new EmployeeImportRowError(2, "department", "ambiguous"));
    }

    [Fact]
    public async Task A_document_or_work_email_already_used_is_a_duplicate()
    {
        var company = await CompanyAsync();
        Assert.Equal(HttpStatusCode.OK, (await ImportAsync(company.Hr, Row(1))).StatusCode);

        var response = await ImportAsync(
            company.Hr, Row(2, documentNumber: "d1"), Row(3, email: Email(1).ToUpperInvariant()));

        await AssertRejectedAsync(response, new(2, "document_number", "duplicate"), new(3, "work_email", "duplicate"));
        await using var context = database.CreateAppContext(company.Id);
        Assert.Equal(1, await context.Employees.CountAsync());
    }

    [Fact]
    public async Task Rows_that_repeat_a_document_or_work_email_are_all_reported()
    {
        var company = await CompanyAsync();

        var response = await ImportAsync(
            company.Hr, Row(1), Row(2, documentNumber: "D1"), Row(3), Row(4, email: Email(3).ToUpperInvariant()));

        await AssertRejectedAsync(
            response,
            new(2, "document_number", "duplicate_in_file"),
            new(3, "document_number", "duplicate_in_file"),
            new(4, "work_email", "duplicate_in_file"),
            new(5, "work_email", "duplicate_in_file"));
        await AssertNothingImportedAsync(company);
    }

    [Fact]
    public async Task A_manager_may_be_an_existing_employee_or_any_other_row()
    {
        var company = await CompanyAsync();
        Assert.Equal(HttpStatusCode.OK, (await ImportAsync(company.Hr, Row(1))).StatusCode);

        var response = await ImportAsync(
            company.Hr, Row(2, manager: Email(4)), Row(3, manager: Email(1).ToUpperInvariant()), Row(4, manager: Email(3)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var context = database.CreateAppContext(company.Id);
        var byEmail = await context.Employees.ToDictionaryAsync(employee => employee.WorkEmail);
        Assert.Equal(byEmail[Email(4)].Id, byEmail[Email(2)].ManagerId);
        Assert.Equal(byEmail[Email(1)].Id, byEmail[Email(3)].ManagerId);
        Assert.Equal(byEmail[Email(3)].Id, byEmail[Email(4)].ManagerId);
        var entry = await context.EmployeeAssignments.SingleAsync(found => found.EmployeeId == byEmail[Email(2)].Id);
        Assert.Equal(byEmail[Email(4)].Id, entry.ManagerId);
    }

    [Fact]
    public async Task Emails_the_database_tells_apart_do_not_break_an_import()
    {
        var company = await CompanyAsync();
        // A final sigma and a plain one: one letter to .NET when ignoring case, two to the unique index.
        Assert.Equal(HttpStatusCode.OK, (await ImportAsync(company.Hr, Row(1, email: "νίκος@andina.example"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ImportAsync(company.Hr, Row(2, email: "νίκοσ@andina.example"))).StatusCode);

        var response = await ImportAsync(company.Hr, Row(3, manager: "νίκος@andina.example"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var context = database.CreateAppContext(company.Id);
        var byEmail = await context.Employees.ToDictionaryAsync(employee => employee.WorkEmail, StringComparer.Ordinal);
        Assert.Equal(byEmail["νίκος@andina.example"].Id, byEmail[Email(3)].ManagerId);
    }

    [Fact]
    public async Task A_name_written_exactly_wins_over_one_that_differs_only_in_accents()
    {
        var company = await CompanyAsync();
        var accented = Position.Create(company.Id, "Técnico", Now);
        await using (var context = database.CreateAppContext(company.Id))
        {
            context.AddRange(accented, Position.Create(company.Id, "Tecnico", Now));
            await context.SaveChangesAsync();
        }

        var neither = await ImportAsync(company.Hr, Row(1, position: "Tècnico"));
        var exact = await ImportAsync(company.Hr, Row(1, position: "TÉCNICO"));

        await AssertRejectedAsync(neither, new EmployeeImportRowError(2, "position", "ambiguous"));
        Assert.Equal(HttpStatusCode.OK, exact.StatusCode);
        await using var after = database.CreateAppContext(company.Id);
        Assert.Equal(accented.Id, (await after.Employees.SingleAsync()).PositionId);
    }

    [Fact]
    public async Task An_account_that_changes_while_importing_is_a_conflict_and_nothing_is_imported()
    {
        var company = await CompanyAsync();
        var email = $"waiting-{Guid.NewGuid():N}@andina.example";
        var accountId = await AccountAsync(AccountRole.Employee, company.Id, email);
        await using var other = database.CreateAppContext(company.Id);
        await using var transaction = await other.Database.BeginTransactionAsync();
        var account = await other.Accounts.SingleAsync(found => found.Id == accountId);
        account.ConcurrencyStamp = Guid.NewGuid().ToString();
        await other.SaveChangesAsync();

        // The import reads the account as it was, then waits for the row to link it.
        var import = ImportAsync(company.Hr, Row(1, email: email));
        await Task.Delay(TimeSpan.FromSeconds(3));
        await transaction.CommitAsync();
        var response = await import;

        Assert.Equal(
            (HttpStatusCode.Conflict, EmployeeImportProblem.ChangedTitle), (response.StatusCode, await TitleAsync(response)));
        await AssertNothingImportedAsync(company);
    }

    [Fact]
    public async Task A_manager_that_is_not_an_email_is_not_valid()
    {
        var company = await CompanyAsync();

        var response = await ImportAsync(company.Hr, Row(1, manager: "Juan Perez"));

        await AssertRejectedAsync(response, new EmployeeImportRowError(2, "manager_email", "invalid"));
    }

    [Fact]
    public async Task A_manager_nobody_has_is_an_error_of_the_row()
    {
        var company = await CompanyAsync();

        var response = await ImportAsync(company.Hr, Row(1, manager: "nobody@andina.example"));

        await AssertRejectedAsync(response, new EmployeeImportRowError(2, "manager_email", "unknown_manager"));
    }

    [Fact]
    public async Task The_rows_of_a_reporting_cycle_are_reported_and_not_those_under_it()
    {
        var company = await CompanyAsync();

        var response = await ImportAsync(
            company.Hr,
            Row(1, manager: Email(2)),
            Row(2, manager: Email(1)),
            Row(3, manager: Email(1)),
            Row(4, manager: Email(4)));

        await AssertRejectedAsync(
            response,
            new(2, "manager_email", "reporting_cycle"),
            new(3, "manager_email", "reporting_cycle"),
            new(5, "manager_email", "reporting_cycle"));
        await AssertNothingImportedAsync(company);
    }

    [Fact]
    public async Task The_account_waiting_for_an_imported_person_becomes_theirs_only_when_the_import_succeeds()
    {
        var company = await CompanyAsync();
        var accountId = await AccountAsync(AccountRole.Employee, company.Id, Email(1));

        Assert.Equal(HttpStatusCode.BadRequest, (await ImportAsync(company.Hr, Row(1), Row(2, position: "Pilot"))).StatusCode);
        await using (var context = database.CreateAppContext(company.Id))
        {
            Assert.Null((await context.Accounts.SingleAsync(account => account.Id == accountId)).EmployeeId);
        }

        Assert.Equal(HttpStatusCode.OK, (await ImportAsync(company.Hr, Row(1))).StatusCode);
        await using (var context = database.CreateAppContext(company.Id))
        {
            var employee = await context.Employees.SingleAsync();
            Assert.Equal(employee.Id, (await context.Accounts.SingleAsync(account => account.Id == accountId)).EmployeeId);
        }
    }

    [Fact]
    public async Task What_another_company_uses_is_free_and_stays_untouched()
    {
        var mine = await CompanyAsync();
        var other = await CompanyAsync();
        Assert.Equal(HttpStatusCode.OK, (await ImportAsync(other.Hr, Row(1))).StatusCode);

        var response = await ImportAsync(mine.Hr, Row(1));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var context = database.CreateAppContext(other.Id);
        Assert.Equal(1, await context.Employees.CountAsync());
    }

    [Fact]
    public async Task A_manager_of_another_company_is_unknown()
    {
        var mine = await CompanyAsync();
        var other = await CompanyAsync();
        Assert.Equal(HttpStatusCode.OK, (await ImportAsync(other.Hr, Row(1))).StatusCode);

        var response = await ImportAsync(mine.Hr, Row(2, manager: Email(1)));

        await AssertRejectedAsync(response, new EmployeeImportRowError(2, "manager_email", "unknown_manager"));
    }

    [Fact]
    public async Task A_thousand_rows_with_a_long_reporting_line_are_imported()
    {
        var company = await CompanyAsync();
        var rows = Enumerable.Range(1, EmployeeCsvReader.MaxRows)
            .Select(number => Row(number, manager: number == EmployeeCsvReader.MaxRows ? "" : Email(number + 1)))
            .ToArray();

        var response = await ImportAsync(company.Hr, rows);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var context = database.CreateAppContext(company.Id);
        Assert.Equal(1000, await context.Employees.CountAsync());
        Assert.Equal(999, await context.Employees.CountAsync(employee => employee.ManagerId != null));
    }

    [Fact]
    public async Task Of_two_imports_of_the_same_people_at_once_only_one_wins()
    {
        var company = await CompanyAsync();
        var rows = Enumerable.Range(1, 50).Select(number => Row(number)).ToArray();

        var responses = await Task.WhenAll(ImportAsync(company.Hr, rows), ImportAsync(company.Hr, rows));

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.BadRequest], responses.Select(response => response.StatusCode).Order());
        await using var context = database.CreateAppContext(company.Id);
        Assert.Equal(50, await context.Employees.CountAsync());
    }

    [Fact]
    public async Task A_wrong_header_is_named()
    {
        var company = await CompanyAsync();

        var response = await SendAsync(company.Hr, Encoding.UTF8.GetBytes(Header + ",salary\n"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var rejection = (await response.Content.ReadFromJsonAsync<EmployeeImportRejection>())!;
        Assert.Equal((EmployeeImportProblem.UnknownHeaderTitle, "salary"), (rejection.Title, rejection.Header));
    }

    [Fact]
    public async Task A_row_that_is_not_well_formed_is_named()
    {
        var company = await CompanyAsync();

        var response = await SendAsync(company.Hr, Encoding.UTF8.GetBytes($"{Header}\n{Row(1)}\nbroken\n"));

        var rejection = (await response.Content.ReadFromJsonAsync<EmployeeImportRejection>())!;
        Assert.Equal((EmployeeImportProblem.MalformedTitle, (int?)3), (rejection.Title, rejection.Row));
        await AssertNothingImportedAsync(company);
    }

    [Fact]
    public async Task An_empty_file_or_one_with_too_many_rows_is_refused()
    {
        var company = await CompanyAsync();

        var empty = await ImportAsync(company.Hr);
        var tooMany = await ImportAsync(company.Hr, [.. Enumerable.Range(1, 1001).Select(number => Row(number))]);

        Assert.Equal(
            (HttpStatusCode.BadRequest, EmployeeImportProblem.NoRowsTitle), (empty.StatusCode, await TitleAsync(empty)));
        Assert.Equal(
            (HttpStatusCode.BadRequest, EmployeeImportProblem.TooManyRowsTitle), (tooMany.StatusCode, await TitleAsync(tooMany)));
        await AssertNothingImportedAsync(company);
    }

    [Fact]
    public async Task A_file_over_one_megabyte_is_too_large()
    {
        var company = await CompanyAsync();

        var response = await SendAsync(company.Hr, new byte[EmployeeCsvReader.MaxBytes + 1]);

        Assert.Equal(
            (HttpStatusCode.RequestEntityTooLarge, EmployeeImportProblem.TooLargeTitle),
            (response.StatusCode, await TitleAsync(response)));
    }

    [Theory]
    [InlineData(AccountRole.CompanyAdmin)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Employee)]
    [InlineData(AccountRole.PlatformAdmin)]
    public async Task Nobody_but_hr_imports(AccountRole role)
    {
        var company = await CompanyAsync();
        var client = await SignedInAsync(role, role == AccountRole.PlatformAdmin ? null : company.Id);

        var response = await ImportAsync(client, Row(1));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await AssertNothingImportedAsync(company);
    }

    [Fact]
    public async Task Without_a_session_nothing_is_imported()
    {
        var response = await ImportAsync(_api.CreateClient(), Row(1));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static string Header => string.Join(',', EmployeeCsvColumns.All);

    private static string Email(int number) => $"person{number:D4}@andina.example";

    // A valid row; the number makes its email and document its own.
    private static string Row(
        int number,
        string firstName = "Ana",
        string documentType = "Passport",
        string? documentNumber = null,
        string? email = null,
        string hireDate = "2026-03-01",
        string position = "Analyst",
        string department = "Sales",
        string manager = "",
        string phone = "",
        string personalEmail = "",
        string address = "") =>
        string.Join(
            ',', firstName, "Perez", documentType, documentNumber ?? $"D{number}", email ?? Email(number), hireDate, position,
            department, manager, phone, personalEmail, address);

    private static Task<HttpResponseMessage> ImportAsync(HttpClient client, params string[] rows) =>
        SendAsync(client, Encoding.UTF8.GetBytes(string.Join('\n', [Header, .. rows])));

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, byte[] file)
    {
        var content = new ByteArrayContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/csv");

        return client.PostAsync(Path, content);
    }

    private static async Task<string> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<EmployeeImportRejection>())!.Title;

    private static async Task AssertRejectedAsync(HttpResponseMessage response, params EmployeeImportRowError[] expected)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var rejection = (await response.Content.ReadFromJsonAsync<EmployeeImportRejection>())!;
        Assert.Equal(EmployeeImportProblem.RowsTitle, rejection.Title);
        Assert.Equal(expected, rejection.Errors);
    }

    private async Task AssertNothingImportedAsync(Tenant company)
    {
        await using var context = database.CreateAppContext(company.Id);
        Assert.Equal(0, await context.Employees.CountAsync());
        Assert.Equal(0, await context.EmployeeAssignments.CountAsync());
        Assert.Equal(0, await context.AuditEntries.CountAsync(entry => entry.Action == AuditEntry.EmployeeCreated));
    }

    private async Task<Tenant> CompanyAsync()
    {
        var company = Company.Create($"import-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
        var department = Department.Create(company.Id, "Sales", Now);
        var position = Position.Create(company.Id, "Analyst", Now);
        var type = IdentityDocumentType.Create(company.Id, "Passport", Now);
        await using (var context = database.CreateAppContext(company.Id))
        {
            context.AddRange(company, department, position, type);
            await context.SaveChangesAsync();
        }

        var email = $"hr-{Guid.NewGuid():N}@example.com";
        var hrAccountId = await AccountAsync(AccountRole.Hr, company.Id, email);

        return new Tenant(company.Id, await LogInAsync(email), hrAccountId, type.Id, position.Id, department.Id);
    }

    private async Task<Guid> AccountAsync(AccountRole role, Guid? companyId, string email)
    {
        using var scope = _api.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = companyId;
        var account = Account.Create(email, role, companyId);
        var created = await scope.ServiceProvider.GetRequiredService<UserManager<Account>>().CreateAsync(account, Password);
        Assert.True(created.Succeeded);

        return account.Id;
    }

    private async Task<HttpClient> SignedInAsync(AccountRole role, Guid? companyId)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";
        await AccountAsync(role, companyId, email);

        return await LogInAsync(email);
    }

    private async Task<HttpClient> LogInAsync(string email)
    {
        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private sealed record Tenant(
        Guid Id, HttpClient Hr, Guid HrAccountId, Guid DocumentTypeId, Guid PositionId, Guid DepartmentId);

    private sealed record TokenResponse(string AccessToken);
}

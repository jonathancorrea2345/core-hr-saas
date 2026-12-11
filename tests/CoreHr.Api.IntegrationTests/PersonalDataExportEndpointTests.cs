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
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Api.IntegrationTests;

/// <summary>HR downloads the personal data of any employee, and anyone with an employee record downloads their own.</summary>
public sealed class PersonalDataExportEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);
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
    public async Task The_file_holds_everything_kept_about_the_employee()
    {
        var company = await CompanyAsync();
        var boss = await HireAsync(company, "Berta");
        var ana = await HireAsync(company, "Ana", request => request with
        {
            Phone = "300 111 2222",
            PersonalEmail = "ana.home@example.com",
            Address = "Calle 1",
            ManagerEmail = boss.WorkEmail,
        });
        var edit = await company.Hr.PutAsJsonAsync($"/employees/{ana.Id}", new EmployeeRequest(
            ana.FirstName, ana.LastName, ana.DocumentTypeId, ana.DocumentNumber, ana.WorkEmail, ana.HireDate,
            company.OtherPositionId, ana.DepartmentId, ana.Phone, ana.PersonalEmail, ana.Address, ana.Version, boss.WorkEmail,
            new DateOnly(2026, 6, 1)));
        Assert.True(edit.IsSuccessStatusCode, await edit.Content.ReadAsStringAsync());
        var own = await SignedInAsync(AccountRole.Employee, company.Company, ana.Id, ana.WorkEmail);
        var content = new ByteArrayContent(Photo);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        Assert.Equal(HttpStatusCode.NoContent, (await own.PutAsync("/me/photo", content)).StatusCode);

        var file = await company.Hr.GetFromJsonAsync<PersonalDataExport>($"/employees/{ana.Id}/data-export");

        Assert.Equal(
            ("Ana", ana.LastName, "Passport", ana.DocumentNumber, ana.WorkEmail, "ana.home@example.com", "300 111 2222", "Calle 1"),
            (file!.FirstName, file.LastName, file.DocumentType, file.DocumentNumber, file.WorkEmail, file.PersonalEmail, file.Phone, file.Address));
        Assert.Equal(
            (ana.HireDate, (DateOnly?)null, "Senior analyst", "Operations / Sales", $"Berta {boss.LastName}"),
            (file.HireDate, file.TerminatedOn, file.Position, file.Department, file.Manager));
        Assert.Equal(
            [
                new ExportedAssignment(ana.HireDate, "Analyst", "Operations / Sales", $"Berta {boss.LastName}"),
                new ExportedAssignment(new DateOnly(2026, 6, 1), "Senior analyst", "Operations / Sales", $"Berta {boss.LastName}"),
            ],
            file.History);
        Assert.Empty(file.Terminations);
        Assert.Equal("image/png", file.Photo!.ContentType);
        Assert.Equal(Photo, file.Photo.Data);
        Assert.Equal([new ExportedAccount(ana.WorkEmail, "Employee", "active")], file.Accounts);
    }

    [Fact]
    public async Task An_employee_without_photo_or_account_gets_those_parts_empty()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");

        var file = await company.Hr.GetFromJsonAsync<PersonalDataExport>($"/employees/{ana.Id}/data-export");

        Assert.Null(file!.Photo);
        Assert.Empty(file.Accounts);
        Assert.Null(file.Manager);
    }

    [Fact]
    public async Task The_accounts_are_the_linked_one_and_the_unlinked_one_with_the_work_email_and_carry_no_secret()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var bob = await HireAsync(company, "Bob");
        var oldEmail = $"ana.old-{_key}@andina.example";
        await SignedInAsync(AccountRole.Employee, company.Company, ana.Id, oldEmail);
        await SignedInAsync(AccountRole.Manager, company.Company, null, ana.WorkEmail);
        await SignedInAsync(AccountRole.Employee, company.Company, bob.Id, bob.WorkEmail);

        var response = await company.Hr.GetAsync($"/employees/{ana.Id}/data-export");
        var raw = await response.Content.ReadAsStringAsync();
        var file = await response.Content.ReadFromJsonAsync<PersonalDataExport>();

        Assert.Equal(
            new[] { oldEmail, ana.WorkEmail }.Order(),
            file!.Accounts.Select(account => account.Email).Order());
        await using var context = database.CreateAppContext(company.Company.Id);
        var exported = await context.Accounts
            .Where(account => account.Email == oldEmail || account.Email == ana.WorkEmail)
            .ToListAsync();
        Assert.Equal(2, exported.Count);
        foreach (var account in exported)
        {
            Assert.DoesNotContain(account.PasswordHash!, raw);
            Assert.DoesNotContain(account.SecurityStamp!, raw);
        }

        Assert.DoesNotContain("password", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("stamp", raw, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_account_of_another_employee_is_not_theirs_even_with_their_work_email()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var bob = await HireAsync(company, "Bob");
        await SignedInAsync(AccountRole.Employee, company.Company, bob.Id, ana.WorkEmail);

        var file = await company.Hr.GetFromJsonAsync<PersonalDataExport>($"/employees/{ana.Id}/data-export");

        Assert.Empty(file!.Accounts);
    }

    [Fact]
    public async Task Who_left_can_be_exported_with_why_they_left()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var left = await company.Hr.PostAsJsonAsync(
            $"/employees/{ana.Id}/termination", new TerminationRequest(new DateOnly(2026, 6, 1), "contract_end", ana.Version));
        Assert.True(left.IsSuccessStatusCode, await left.Content.ReadAsStringAsync());

        var file = await company.Hr.GetFromJsonAsync<PersonalDataExport>($"/employees/{ana.Id}/data-export");

        Assert.Equal(new DateOnly(2026, 6, 1), file!.TerminatedOn);
        Assert.Equal((null, null, null), (file.Position, file.Department, file.Manager));
        Assert.Equal([new ExportedTermination(new DateOnly(2026, 6, 1), "contract_end", null)], file.Terminations);
        Assert.Single(file.History);
    }

    [Theory]
    [InlineData(AccountRole.CompanyAdmin)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Employee)]
    [InlineData(AccountRole.PlatformAdmin)]
    public async Task Only_HR_exports_an_employee_by_id(AccountRole role)
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var platform = role == AccountRole.PlatformAdmin;
        var client = await SignedInAsync(role, platform ? null : company.Company, platform ? null : ana.Id);

        var response = await client.GetAsync($"/employees/{ana.Id}/data-export");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await ExportEntriesAsync(company));
    }

    [Fact]
    public async Task An_employee_of_another_company_is_as_missing_as_one_that_does_not_exist()
    {
        var company = await CompanyAsync();
        var other = await CompanyAsync();
        var ana = await HireAsync(other, "Ana");

        var theirs = await company.Hr.GetAsync($"/employees/{ana.Id}/data-export");
        var nobody = await company.Hr.GetAsync($"/employees/{Guid.NewGuid()}/data-export");

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (theirs.StatusCode, nobody.StatusCode));
        Assert.Empty(await ExportEntriesAsync(company));
        Assert.Empty(await ExportEntriesAsync(other));
    }

    [Theory]
    [InlineData(AccountRole.Employee)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Hr)]
    [InlineData(AccountRole.CompanyAdmin)]
    public async Task Whoever_has_an_employee_record_downloads_their_own_whatever_their_role(AccountRole role)
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var bob = await HireAsync(company, "Bob");
        var client = await SignedInAsync(role, company.Company, ana.Id);

        var file = await client.GetFromJsonAsync<PersonalDataExport>($"/me/data-export?id={bob.Id}");

        Assert.Equal(ana.WorkEmail, file!.WorkEmail);
    }

    [Fact]
    public async Task An_account_without_an_employee_has_nothing_to_download()
    {
        var company = await CompanyAsync();
        var client = await SignedInAsync(AccountRole.Manager, company.Company, null);

        var response = await client.GetAsync("/me/data-export");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(await ExportEntriesAsync(company));
    }

    [Fact]
    public async Task The_platform_admin_and_nobody_signed_in_cannot_download()
    {
        var platform = await SignedInAsync(AccountRole.PlatformAdmin, null, null);

        var asPlatform = await platform.GetAsync("/me/data-export");
        var own = await _api.CreateClient().GetAsync("/me/data-export");
        var byId = await _api.CreateClient().GetAsync($"/employees/{Guid.NewGuid()}/data-export");

        Assert.Equal(
            (HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized),
            (asPlatform.StatusCode, own.StatusCode, byId.StatusCode));
    }

    [Fact]
    public async Task Each_export_is_recorded_with_who_made_it_and_of_whom_and_none_of_the_data()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var own = await SignedInAsync(AccountRole.Employee, company.Company, ana.Id);

        await company.Hr.GetAsync($"/employees/{ana.Id}/data-export");
        await own.GetAsync("/me/data-export");
        var entries = await ExportEntriesAsync(company);

        Assert.Equal(2, entries.Count);
        Assert.Equal(2, entries.Select(entry => entry.AccountId).Distinct().Count());
        Assert.All(entries, entry =>
        {
            Assert.Equal(ana.Id, entry.SubjectId);
            Assert.Equal((null, null, null), (entry.Field, entry.OldValue, entry.NewValue));
        });
    }

    [Fact]
    public async Task The_current_account_says_whether_it_has_an_employee_record()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var linked = await SignedInAsync(AccountRole.Manager, company.Company, ana.Id);

        var with = await linked.GetFromJsonAsync<CurrentAccountResponse>("/auth/me");
        var without = await company.Hr.GetFromJsonAsync<CurrentAccountResponse>("/auth/me");

        Assert.Equal((true, false), (with!.HasEmployee, without!.HasEmployee));
    }

    private async Task<List<AuditEntry>> ExportEntriesAsync(Tenant company)
    {
        await using var context = database.CreateAppContext(company.Company.Id);

        return await context.AuditEntries.Where(entry => entry.Action == AuditEntry.EmployeeDataExported).ToListAsync();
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

    private async Task<Tenant> CompanyAsync()
    {
        var company = Company.Create($"export-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
        var parent = Department.Create(company.Id, "Operations", Now);
        var department = Department.Create(company.Id, "Sales", Now, parent);
        var position = Position.Create(company.Id, "Analyst", Now);
        var other = Position.Create(company.Id, "Senior analyst", Now);
        var type = IdentityDocumentType.Create(company.Id, "Passport", Now);
        await using (var context = database.CreateAppContext(company.Id))
        {
            context.AddRange(company, parent, department, position, other, type);
            await context.SaveChangesAsync();
        }

        return new Tenant(company, await SignedInAsync(AccountRole.Hr, company, null), type.Id, position.Id, other.Id, department.Id);
    }

    // The account is tied to its employee as an invitation would have done.
    private async Task<HttpClient> SignedInAsync(AccountRole role, Company? company, Guid? employeeId, string? email = null)
    {
        email ??= $"user-{Guid.NewGuid():N}@example.com";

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

    private sealed record Tenant(
        Company Company, HttpClient Hr, Guid DocumentTypeId, Guid PositionId, Guid OtherPositionId, Guid DepartmentId);

    private sealed record TokenResponse(string AccessToken);
}

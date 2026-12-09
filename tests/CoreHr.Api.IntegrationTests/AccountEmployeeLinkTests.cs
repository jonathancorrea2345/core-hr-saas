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
using CoreHr.Domain.Companies;
using CoreHr.Domain.Employees;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CoreHr.Api.IntegrationTests;

/// <summary>An account is tied to the employee that has its email as work email, and the database keeps that tie inside one company.</summary>
public sealed class AccountEmployeeLinkTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    // Emails are unique in the whole system and the database is shared by the tests of the class.
    private readonly string _key = Guid.NewGuid().ToString("N");

    private WebApplicationFactory<Program> _api = null!;

    private string Mail(string name) => $"{name}-{_key}@andina.example";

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
    public async Task Inviting_the_work_email_of_an_employee_links_the_new_account_to_them()
    {
        var company = await CompanyAsync();
        var ana = await CreateEmployeeAsync(company, Mail("ana"));

        var response = await company.Admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(Mail("ana"), "Employee"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(ana.Id, (await AccountAsync(company, Mail("ana"))).EmployeeId);
    }

    [Fact]
    public async Task The_link_ignores_the_case_of_the_email()
    {
        var company = await CompanyAsync();
        var ana = await CreateEmployeeAsync(company, Mail("ana"));

        await company.Admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(Mail("ana").ToUpperInvariant(), "Employee"));

        Assert.Equal(ana.Id, (await AccountAsync(company, Mail("ana").ToUpperInvariant())).EmployeeId);
    }

    [Fact]
    public async Task Inviting_an_email_nobody_works_with_leaves_the_account_without_a_link()
    {
        var company = await CompanyAsync();
        await CreateEmployeeAsync(company, Mail("ana"));

        await company.Admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(Mail("someone"), "Manager"));

        Assert.Null((await AccountAsync(company, Mail("someone"))).EmployeeId);
    }

    [Fact]
    public async Task An_employee_of_another_company_with_the_same_email_is_not_linked()
    {
        var company = await CompanyAsync();
        var other = await CompanyAsync();
        await CreateEmployeeAsync(other, Mail("ana"));

        await company.Admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(Mail("ana"), "Employee"));

        Assert.Null((await AccountAsync(company, Mail("ana"))).EmployeeId);
    }

    [Fact]
    public async Task Creating_the_employee_of_an_account_that_already_exists_links_it()
    {
        var company = await CompanyAsync();
        await company.Admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(Mail("ana"), "Employee"));
        Assert.Null((await AccountAsync(company, Mail("ana"))).EmployeeId);

        var ana = await CreateEmployeeAsync(company, Mail("ana"));

        Assert.Equal(ana.Id, (await AccountAsync(company, Mail("ana"))).EmployeeId);
    }

    [Fact]
    public async Task The_account_of_another_company_with_the_same_email_is_not_linked_to_a_new_employee()
    {
        var company = await CompanyAsync();
        var other = await CompanyAsync();
        await other.Admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(Mail("ana"), "Employee"));

        await CreateEmployeeAsync(company, Mail("ana"));

        Assert.Null((await AccountAsync(other, Mail("ana"))).EmployeeId);
    }

    [Fact]
    public async Task Changing_the_work_email_keeps_the_link()
    {
        var company = await CompanyAsync();
        var ana = await CreateEmployeeAsync(company, Mail("ana"));
        await company.Admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(Mail("ana"), "Employee"));

        var edit = await company.Hr.PutAsJsonAsync($"/employees/{ana.Id}", company.NewEmployee(Mail("ana.new")) with { Version = ana.Version });

        Assert.Equal(HttpStatusCode.NoContent, edit.StatusCode);
        Assert.Equal(ana.Id, (await AccountAsync(company, Mail("ana"))).EmployeeId);
    }

    [Fact]
    public async Task The_database_refuses_to_link_an_account_to_an_employee_of_another_company()
    {
        var company = await CompanyAsync();
        var other = await CompanyAsync();
        var zed = await CreateEmployeeAsync(other, Mail("zed"));
        await company.Admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(Mail("ana"), "Employee"));
        var account = await AccountAsync(company, Mail("ana"));

        await using var context = database.CreateAppContext(company.Company.Id);
        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlAsync($"UPDATE accounts SET employee_id = {zed.Id} WHERE id = {account.Id}"));

        Assert.Equal("23503", exception.SqlState);
    }

    [Fact]
    public async Task The_database_refuses_a_second_account_for_the_same_employee()
    {
        var company = await CompanyAsync();
        var ana = await CreateEmployeeAsync(company, Mail("ana"));
        await company.Admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(Mail("ana"), "Employee"));
        await company.Admin.PostAsJsonAsync("/users/invitations", new InviteUserRequest(Mail("second"), "Employee"));
        var second = await AccountAsync(company, Mail("second"));

        await using var context = database.CreateAppContext(company.Company.Id);
        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlAsync($"UPDATE accounts SET employee_id = {ana.Id} WHERE id = {second.Id}"));

        Assert.Equal("23505", exception.SqlState);
    }

    private async Task<Account> AccountAsync(Tenant company, string email)
    {
        await using var context = database.CreateAppContext(company.Company.Id);

        return await context.Accounts.SingleAsync(account => account.NormalizedEmail == email.ToUpperInvariant());
    }

    private async Task<EmployeeResponse> CreateEmployeeAsync(Tenant company, string workEmail)
    {
        var response = await company.Hr.PostAsJsonAsync("/employees", company.NewEmployee(workEmail));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<EmployeeResponse>())!;
    }

    private async Task<Tenant> CompanyAsync()
    {
        var company = Company.Create($"link-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
        var department = Department.Create(company.Id, "Sales", Now);
        var position = Position.Create(company.Id, "Analyst", Now);
        var type = IdentityDocumentType.Create(company.Id, "Passport", Now);
        await using (var context = database.CreateAppContext(company.Id))
        {
            context.AddRange(company, department, position, type);
            await context.SaveChangesAsync();
        }

        return new Tenant(
            company,
            await SignedInAsync(AccountRole.CompanyAdmin, company),
            await SignedInAsync(AccountRole.Hr, company),
            type.Id,
            position.Id,
            department.Id);
    }

    private async Task<HttpClient> SignedInAsync(AccountRole role, Company company)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";

        using (var scope = _api.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = company.Id;
            var created = await scope.ServiceProvider.GetRequiredService<UserManager<Account>>()
                .CreateAsync(Account.Create(email, role, company.Id), Password);
            Assert.True(created.Succeeded);
        }

        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private sealed record Tenant(
        Company Company, HttpClient Admin, HttpClient Hr, Guid DocumentTypeId, Guid PositionId, Guid DepartmentId)
    {
        public EmployeeRequest NewEmployee(string workEmail) => new(
            "Ana", "Restrepo", DocumentTypeId, Guid.NewGuid().ToString("N")[..12], workEmail,
            new DateOnly(2026, 3, 1), PositionId, DepartmentId, Version: 1);
    }

    private sealed record TokenResponse(string AccessToken);
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CoreHr.Api.IntegrationTests.Mail;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Application.Mail;
using CoreHr.Contracts.Authentication;
using CoreHr.Contracts.Departments;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CoreHr.Api.IntegrationTests;

/// <summary>HR keeps the departments of its company: create, list, rename, move and delete.</summary>
public sealed class DepartmentEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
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

    // ---- Create and list

    [Fact]
    public async Task A_root_department_is_created_and_listed_without_a_parent()
    {
        var hr = await HrAsync();

        var response = await hr.PostAsJsonAsync("/departments", new DepartmentRequest("Finance", null));
        var created = await response.Content.ReadFromJsonAsync<DepartmentResponse>();
        var list = await hr.GetFromJsonAsync<List<DepartmentResponse>>("/departments");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("Finance", created!.Name);
        Assert.Null(created.ParentId);
        Assert.Contains(list!, department => department.Id == created.Id && department.ParentId is null);
    }

    [Fact]
    public async Task A_subdepartment_is_created_under_its_parent_and_the_name_is_trimmed()
    {
        var hr = await HrAsync();
        var finance = await CreateAsync(hr, "Finance");

        var response = await hr.PostAsJsonAsync("/departments", new DepartmentRequest("  Treasury ", finance.Id));
        var created = await response.Content.ReadFromJsonAsync<DepartmentResponse>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("Treasury", created!.Name);
        Assert.Equal(finance.Id, created.ParentId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_name_is_rejected_and_nothing_is_created(string name)
    {
        var hr = await HrAsync();

        var response = await hr.PostAsJsonAsync("/departments", new DepartmentRequest(name, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await hr.GetFromJsonAsync<List<DepartmentResponse>>("/departments") ?? []);
    }

    [Fact]
    public async Task A_name_of_100_characters_is_accepted_and_one_of_101_is_not()
    {
        var hr = await HrAsync();

        var ok = await hr.PostAsJsonAsync("/departments", new DepartmentRequest(new string('a', 100), null));
        var tooLong = await hr.PostAsJsonAsync("/departments", new DepartmentRequest(new string('b', 101), null));

        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
    }

    [Fact]
    public async Task A_parent_of_another_company_and_one_that_does_not_exist_get_the_same_bad_request()
    {
        var hr = await HrAsync();
        var foreign = await CreateAsync(await HrAsync(), "Finance");

        var ofOther = await hr.PostAsJsonAsync("/departments", new DepartmentRequest("Treasury", foreign.Id));
        var unknown = await hr.PostAsJsonAsync("/departments", new DepartmentRequest("Treasury", Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.BadRequest, ofOther.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(await ofOther.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_list_only_has_the_departments_of_the_company()
    {
        var hr = await HrAsync();
        var mine = await CreateAsync(hr, "Mine");
        var theirs = await CreateAsync(await HrAsync(), "Theirs");

        var list = await hr.GetFromJsonAsync<List<DepartmentResponse>>("/departments");

        Assert.Contains(list!, department => department.Id == mine.Id);
        Assert.DoesNotContain(list!, department => department.Id == theirs.Id);
    }

    // ---- Unique name among siblings

    [Theory]
    [InlineData("Treasury")]
    [InlineData("TREASURY")]
    public async Task A_sibling_with_the_same_name_is_a_conflict_even_with_other_letter_case(string name)
    {
        var hr = await HrAsync();
        var finance = await CreateAsync(hr, "Finance");
        await CreateAsync(hr, "Treasury", finance.Id);

        var response = await hr.PostAsJsonAsync("/departments", new DepartmentRequest(name, finance.Id));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(DepartmentProblem.DuplicateNameTitle, await TitleAsync(response));
    }

    [Fact]
    public async Task Two_roots_cannot_share_a_name_but_the_same_name_works_under_another_parent()
    {
        var hr = await HrAsync();
        var finance = await CreateAsync(hr, "Finance");
        var sales = await CreateAsync(hr, "Sales");
        await CreateAsync(hr, "Support", finance.Id);

        var secondRoot = await hr.PostAsJsonAsync("/departments", new DepartmentRequest("finance", null));
        var underOther = await hr.PostAsJsonAsync("/departments", new DepartmentRequest("Support", sales.Id));

        Assert.Equal(HttpStatusCode.Conflict, secondRoot.StatusCode);
        Assert.Equal(HttpStatusCode.Created, underOther.StatusCode);
    }

    [Fact]
    public async Task Two_creations_of_the_same_name_at_once_leave_one()
    {
        var hr = await HrAsync();

        var results = await Task.WhenAll(
            hr.PostAsJsonAsync("/departments", new DepartmentRequest("Finance", null)),
            hr.PostAsJsonAsync("/departments", new DepartmentRequest("Finance", null)));

        Assert.Single(results, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Single(await hr.GetFromJsonAsync<List<DepartmentResponse>>("/departments") ?? []);
    }

    [Fact]
    public async Task Renaming_to_the_name_of_a_sibling_is_a_conflict_and_changes_nothing()
    {
        var hr = await HrAsync();
        var finance = await CreateAsync(hr, "Finance");
        var sales = await CreateAsync(hr, "Sales");

        var response = await hr.PutAsJsonAsync($"/departments/{sales.Id}", new DepartmentRequest("FINANCE", null));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Sales", (await NameOfAsync(hr, sales.Id)));
        Assert.Equal("Finance", (await NameOfAsync(hr, finance.Id)));
    }

    [Fact]
    public async Task Moving_next_to_a_sibling_with_the_same_name_is_a_conflict()
    {
        var hr = await HrAsync();
        var finance = await CreateAsync(hr, "Finance");
        var sales = await CreateAsync(hr, "Sales");
        await CreateAsync(hr, "Support", finance.Id);
        var support = await CreateAsync(hr, "Support", sales.Id);

        var response = await hr.PutAsJsonAsync($"/departments/{support.Id}", new DepartmentRequest("Support", finance.Id));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    // ---- Rename and move

    [Fact]
    public async Task A_department_is_renamed_and_only_the_letter_case_may_change()
    {
        var hr = await HrAsync();
        var finance = await CreateAsync(hr, "finance");

        var renamed = await hr.PutAsJsonAsync($"/departments/{finance.Id}", new DepartmentRequest(" Accounting ", null));
        var recased = await hr.PutAsJsonAsync($"/departments/{finance.Id}", new DepartmentRequest("ACCOUNTING", null));

        Assert.Equal(HttpStatusCode.NoContent, renamed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, recased.StatusCode);
        Assert.Equal("ACCOUNTING", await NameOfAsync(hr, finance.Id));
    }

    [Fact]
    public async Task A_department_moves_with_its_subdepartments_and_back_to_the_top()
    {
        var hr = await HrAsync();
        var finance = await CreateAsync(hr, "Finance");
        var sales = await CreateAsync(hr, "Sales");
        var treasury = await CreateAsync(hr, "Treasury", finance.Id);
        var audit = await CreateAsync(hr, "Audit", treasury.Id);

        var moved = await hr.PutAsJsonAsync($"/departments/{treasury.Id}", new DepartmentRequest("Treasury", sales.Id));
        var list = await hr.GetFromJsonAsync<List<DepartmentResponse>>("/departments");
        var toTop = await hr.PutAsJsonAsync($"/departments/{treasury.Id}", new DepartmentRequest("Treasury", null));
        var after = await hr.GetFromJsonAsync<List<DepartmentResponse>>("/departments");

        Assert.Equal(HttpStatusCode.NoContent, moved.StatusCode);
        Assert.Equal(sales.Id, list!.Single(department => department.Id == treasury.Id).ParentId);
        Assert.Equal(treasury.Id, list!.Single(department => department.Id == audit.Id).ParentId);
        Assert.Equal(HttpStatusCode.NoContent, toTop.StatusCode);
        Assert.Null(after!.Single(department => department.Id == treasury.Id).ParentId);
    }

    [Fact]
    public async Task The_same_name_and_parent_are_accepted_without_changes()
    {
        var hr = await HrAsync();
        var finance = await CreateAsync(hr, "Finance");
        var treasury = await CreateAsync(hr, "Treasury", finance.Id);

        var response = await hr.PutAsJsonAsync($"/departments/{treasury.Id}", new DepartmentRequest("Treasury", finance.Id));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task A_department_cannot_move_under_itself_or_a_descendant()
    {
        var hr = await HrAsync();
        var finance = await CreateAsync(hr, "Finance");
        var treasury = await CreateAsync(hr, "Treasury", finance.Id);
        var audit = await CreateAsync(hr, "Audit", treasury.Id);

        var underItself = await hr.PutAsJsonAsync($"/departments/{finance.Id}", new DepartmentRequest("Finance", finance.Id));
        var underChild = await hr.PutAsJsonAsync($"/departments/{finance.Id}", new DepartmentRequest("Finance", treasury.Id));
        var underGrandchild = await hr.PutAsJsonAsync($"/departments/{finance.Id}", new DepartmentRequest("Finance", audit.Id));

        foreach (var response in new[] { underItself, underChild, underGrandchild })
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal(DepartmentProblem.CycleTitle, await TitleAsync(response));
        }

        Assert.Null((await hr.GetFromJsonAsync<List<DepartmentResponse>>("/departments"))!.Single(d => d.Id == finance.Id).ParentId);
    }

    [Fact]
    public async Task Two_moves_that_put_each_department_under_the_other_at_once_leave_no_cycle()
    {
        var hr = await HrAsync();
        var first = await CreateAsync(hr, "First");
        var second = await CreateAsync(hr, "Second");

        var results = await Task.WhenAll(
            hr.PutAsJsonAsync($"/departments/{first.Id}", new DepartmentRequest("First", second.Id)),
            hr.PutAsJsonAsync($"/departments/{second.Id}", new DepartmentRequest("Second", first.Id)));

        Assert.Single(results, response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
        var list = await hr.GetFromJsonAsync<List<DepartmentResponse>>("/departments");
        Assert.Single(list!, department => department.ParentId is null);
    }

    [Fact]
    public async Task A_parent_of_another_company_or_unknown_cannot_be_moved_under()
    {
        var hr = await HrAsync();
        var finance = await CreateAsync(hr, "Finance");
        var foreign = await CreateAsync(await HrAsync(), "Other");

        var ofOther = await hr.PutAsJsonAsync($"/departments/{finance.Id}", new DepartmentRequest("Finance", foreign.Id));
        var unknown = await hr.PutAsJsonAsync($"/departments/{finance.Id}", new DepartmentRequest("Finance", Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.BadRequest, ofOther.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    [Fact]
    public async Task Renaming_to_a_blank_name_is_rejected()
    {
        var hr = await HrAsync();
        var finance = await CreateAsync(hr, "Finance");

        var response = await hr.PutAsJsonAsync($"/departments/{finance.Id}", new DepartmentRequest("  ", null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Finance", await NameOfAsync(hr, finance.Id));
    }

    // ---- Delete

    [Fact]
    public async Task A_department_without_subdepartments_is_deleted()
    {
        var hr = await HrAsync();
        var finance = await CreateAsync(hr, "Finance");

        var response = await hr.DeleteAsync($"/departments/{finance.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.DoesNotContain(await hr.GetFromJsonAsync<List<DepartmentResponse>>("/departments") ?? [], d => d.Id == finance.Id);
    }

    [Fact]
    public async Task A_department_with_subdepartments_is_not_deleted_until_they_are()
    {
        var hr = await HrAsync();
        var finance = await CreateAsync(hr, "Finance");
        var treasury = await CreateAsync(hr, "Treasury", finance.Id);

        var blocked = await hr.DeleteAsync($"/departments/{finance.Id}");
        await hr.DeleteAsync($"/departments/{treasury.Id}");
        var allowed = await hr.DeleteAsync($"/departments/{finance.Id}");

        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal(DepartmentProblem.HasChildrenTitle, await TitleAsync(blocked));
        Assert.Equal(HttpStatusCode.NoContent, allowed.StatusCode);
    }

    // ---- Isolation and access

    [Fact]
    public async Task A_department_of_another_company_and_an_unknown_one_get_the_same_not_found()
    {
        var hr = await HrAsync();
        var foreign = await CreateAsync(await HrAsync(), "Finance");
        var unknownId = Guid.NewGuid();

        var rename = await hr.PutAsJsonAsync($"/departments/{foreign.Id}", new DepartmentRequest("X", null));
        var renameUnknown = await hr.PutAsJsonAsync($"/departments/{unknownId}", new DepartmentRequest("X", null));
        var delete = await hr.DeleteAsync($"/departments/{foreign.Id}");
        var deleteUnknown = await hr.DeleteAsync($"/departments/{unknownId}");

        Assert.All(new[] { rename, renameUnknown, delete, deleteUnknown }, response => Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));
        Assert.Equal(await rename.Content.ReadAsStringAsync(), await renameUnknown.Content.ReadAsStringAsync());
        Assert.Equal(await delete.Content.ReadAsStringAsync(), await deleteUnknown.Content.ReadAsStringAsync());
        Assert.Equal("Finance", await DepartmentNameInDatabaseAsync(foreign.Id));
    }

    [Theory]
    [InlineData(AccountRole.CompanyAdmin)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Employee)]
    [InlineData(AccountRole.PlatformAdmin)]
    public async Task Only_hr_can_use_the_department_endpoints(AccountRole role)
    {
        var hr = await HrAsync();
        var finance = await CreateAsync(hr, "Finance");
        var company = role == AccountRole.PlatformAdmin ? null : await CreateCompanyAsync();
        var other = await SignedInAsync(role, company);

        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/departments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync("/departments", new DepartmentRequest("X", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PutAsJsonAsync($"/departments/{finance.Id}", new DepartmentRequest("X", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync($"/departments/{finance.Id}")).StatusCode);
        Assert.Equal("Finance", await NameOfAsync(hr, finance.Id));
    }

    [Fact]
    public async Task Without_a_session_every_department_endpoint_answers_unauthorized()
    {
        var anonymous = _api.CreateClient();
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/departments")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/departments", new DepartmentRequest("X", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsJsonAsync($"/departments/{id}", new DepartmentRequest("X", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync($"/departments/{id}")).StatusCode);
    }

    [Fact]
    public async Task A_control_character_is_rejected_and_another_form_of_an_accent_is_a_duplicate()
    {
        var hr = await HrAsync();
        await CreateAsync(hr, "T\u00e9cnico");

        var control = await hr.PostAsJsonAsync("/departments", new DepartmentRequest("a\0b", null));
        var decomposed = await hr.PostAsJsonAsync("/departments", new DepartmentRequest("Te\u0301cnico", null));

        Assert.Equal(HttpStatusCode.BadRequest, control.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, decomposed.StatusCode);
    }

    // ---- Helpers

    [Fact]
    public async Task Accented_names_are_listed_in_alphabetical_order()
    {
        var client = await HrAsync();
        foreach (var name in new[] { "Zapata", "Álvarez", "Ñúñez", "benítez" })
        {
            await CreateAsync(client, name);
        }

        var listed = await client.GetFromJsonAsync<DepartmentResponse[]>("/departments");

        Assert.Equal(["Álvarez", "benítez", "Ñúñez", "Zapata"], listed!.Select(item => item.Name));
    }

    private async Task<HttpClient> HrAsync() => await SignedInAsync(AccountRole.Hr, await CreateCompanyAsync());

    private static async Task<DepartmentResponse> CreateAsync(HttpClient client, string name, Guid? parentId = null)
    {
        var response = await client.PostAsJsonAsync("/departments", new DepartmentRequest(name, parentId));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<DepartmentResponse>())!;
    }

    private static async Task<string> NameOfAsync(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<List<DepartmentResponse>>("/departments"))!.Single(department => department.Id == id).Name;

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>())?.Title;

    private async Task<Company> CreateCompanyAsync()
    {
        var company = Company.Create($"dept-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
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

    private async Task<string> DepartmentNameInDatabaseAsync(Guid id)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"SELECT name FROM departments WHERE id = '{id}'", connection);

        return (string)(await command.ExecuteScalarAsync())!;
    }

    private sealed record TokenResponse(string AccessToken);
}

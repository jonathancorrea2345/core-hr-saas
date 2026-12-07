using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CoreHr.Api.IntegrationTests.Mail;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Application.Mail;
using CoreHr.Contracts.Authentication;
using CoreHr.Contracts.DocumentTypes;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Auditing;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Api.IntegrationTests;

/// <summary>The Company Admin keeps the identity document types of its company; HR reads them.</summary>
public sealed class DocumentTypeEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Path = "/identity-document-types";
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

    // ---- Create, list, rename and delete

    [Fact]
    public async Task The_company_admin_creates_a_type_and_both_the_admin_and_hr_list_it_in_order()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var hr = await SignedInAsync(AccountRole.Hr, company);
        await CreateAsync(admin, "passport");

        var response = await admin.PostAsJsonAsync(Path, new DocumentTypeRequest("  Driver licence "));
        var created = await response.Content.ReadFromJsonAsync<DocumentTypeResponse>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("Driver licence", created!.Name);
        Assert.Equal(["Driver licence", "passport"], (await ListAsync(hr)).Select(type => type.Name));
        Assert.Equal(await ListAsync(hr), await ListAsync(admin));
    }

    [Fact]
    public async Task The_company_admin_renames_and_deletes_a_type()
    {
        var admin = await AdminAsync();
        var type = await CreateAsync(admin, "Passport");

        var renamed = await admin.PutAsJsonAsync($"{Path}/{type.Id}", new DocumentTypeRequest("Travel passport"));
        Assert.Equal(HttpStatusCode.NoContent, renamed.StatusCode);
        Assert.Equal(["Travel passport"], (await ListAsync(admin)).Select(item => item.Name));

        var deleted = await admin.DeleteAsync($"{Path}/{type.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Empty(await ListAsync(admin));
    }

    // ---- Rejections

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("Pass\tport")]
    public async Task An_invalid_name_is_rejected(string? name)
    {
        var admin = await AdminAsync();
        var type = await CreateAsync(admin, "Passport");

        var created = await admin.PostAsJsonAsync(Path, new DocumentTypeRequest(name!));
        var renamed = await admin.PutAsJsonAsync($"{Path}/{type.Id}", new DocumentTypeRequest(name!));

        Assert.Equal(HttpStatusCode.BadRequest, created.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, renamed.StatusCode);
        Assert.Equal(DocumentTypeProblem.InvalidNameTitle, await TitleAsync(created));
        Assert.Equal([type], await ListAsync(admin));
    }

    [Fact]
    public async Task A_repeated_name_is_a_conflict_even_with_other_letter_case()
    {
        var admin = await AdminAsync();
        await CreateAsync(admin, "Passport");
        var other = await CreateAsync(admin, "National ID");

        var created = await admin.PostAsJsonAsync(Path, new DocumentTypeRequest("PASSPORT"));
        var renamed = await admin.PutAsJsonAsync($"{Path}/{other.Id}", new DocumentTypeRequest("passport"));

        Assert.Equal(HttpStatusCode.Conflict, created.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, renamed.StatusCode);
        Assert.Equal(DocumentTypeProblem.DuplicateNameTitle, await TitleAsync(created));
        Assert.Equal(["National ID", "Passport"], (await ListAsync(admin)).Select(type => type.Name));
    }

    [Fact]
    public async Task A_type_of_another_company_is_as_missing_as_one_that_does_not_exist()
    {
        var admin = await AdminAsync();
        var stranger = await AdminAsync();
        var foreign = await CreateAsync(stranger, "Passport");

        foreach (var id in new[] { foreign.Id, Guid.NewGuid() })
        {
            var renamed = await admin.PutAsJsonAsync($"{Path}/{id}", new DocumentTypeRequest("Stolen"));
            var deleted = await admin.DeleteAsync($"{Path}/{id}");

            Assert.Equal(HttpStatusCode.NotFound, renamed.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, deleted.StatusCode);
        }

        Assert.Equal([foreign], await ListAsync(stranger));
    }

    // ---- Roles

    [Theory]
    [InlineData(AccountRole.Hr)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Employee)]
    public async Task Only_the_company_admin_changes_types(AccountRole role)
    {
        var client = await SignedInAsync(role, await CreateCompanyAsync());
        var id = Guid.NewGuid();

        var created = await client.PostAsJsonAsync(Path, new DocumentTypeRequest("Passport"));
        var renamed = await client.PutAsJsonAsync($"{Path}/{id}", new DocumentTypeRequest("Passport"));
        var deleted = await client.DeleteAsync($"{Path}/{id}");

        Assert.All(
            [created, renamed, deleted],
            response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));
    }

    [Theory]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Employee)]
    [InlineData(AccountRole.PlatformAdmin)]
    public async Task Other_roles_cannot_list_types(AccountRole role)
    {
        var company = role == AccountRole.PlatformAdmin ? null : await CreateCompanyAsync();
        var client = await SignedInAsync(role, company);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Path)).StatusCode);
    }

    [Fact]
    public async Task Without_a_session_nothing_is_offered()
    {
        var response = await _api.CreateClient().GetAsync(Path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---- Audit

    [Fact]
    public async Task Creating_renaming_and_deleting_are_recorded_with_the_type_they_changed()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);

        var type = await CreateAsync(admin, "Passport");
        await admin.PutAsJsonAsync($"{Path}/{type.Id}", new DocumentTypeRequest("Travel passport"));
        await admin.DeleteAsync($"{Path}/{type.Id}");

        var entries = await EntriesAsync(company);
        Assert.All(entries, entry => Assert.Equal(type.Id, entry.SubjectId));
        Assert.Equal(
            [
                (AuditEntry.DocumentTypeCreated, "name", null, "Passport"),
                (AuditEntry.DocumentTypeRenamed, "name", "Passport", "Travel passport"),
                (AuditEntry.DocumentTypeDeleted, "name", "Travel passport", null),
            ],
            entries.Select(entry => (entry.Action, entry.Field!, entry.OldValue, entry.NewValue)));
    }

    [Fact]
    public async Task Nothing_is_recorded_for_a_rejected_change_or_for_the_same_name()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var type = await CreateAsync(admin, "Passport");

        await admin.PostAsJsonAsync(Path, new DocumentTypeRequest("passport"));
        await admin.PutAsJsonAsync($"{Path}/{type.Id}", new DocumentTypeRequest("  "));
        var same = await admin.PutAsJsonAsync($"{Path}/{type.Id}", new DocumentTypeRequest(" Passport "));

        Assert.Equal(HttpStatusCode.NoContent, same.StatusCode);
        Assert.Single(await EntriesAsync(company));
    }

    private async Task<List<AuditEntry>> EntriesAsync(Company company)
    {
        await using var context = database.CreateAppContext(company.Id);

        // The ids are time ordered, so this is the order in which the changes were made.
        return await context.AuditEntries.OrderBy(entry => entry.OccurredAt).ThenBy(entry => entry.Id).ToListAsync();
    }

    private async Task<HttpClient> AdminAsync() =>
        await SignedInAsync(AccountRole.CompanyAdmin, await CreateCompanyAsync());

    [Fact]
    public async Task Accented_names_are_listed_in_alphabetical_order()
    {
        var client = await SignedInAsync(AccountRole.CompanyAdmin, await CreateCompanyAsync());
        foreach (var name in new[] { "Zapata", "Álvarez", "Ñúñez", "benítez" })
        {
            await CreateAsync(client, name);
        }

        var listed = await client.GetFromJsonAsync<DocumentTypeResponse[]>("/identity-document-types");

        Assert.Equal(["Álvarez", "benítez", "Ñúñez", "Zapata"], listed!.Select(item => item.Name));
    }

    private static async Task<DocumentTypeResponse> CreateAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync(Path, new DocumentTypeRequest(name));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<DocumentTypeResponse>())!;
    }

    private static async Task<List<DocumentTypeResponse>> ListAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<DocumentTypeResponse>>(Path))!;

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>())?.Title;

    // Added directly, so the company starts without the default types and each test sees only its own.
    private async Task<Company> CreateCompanyAsync()
    {
        var company = Company.Create($"documents-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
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

    private sealed record TokenResponse(string AccessToken);
}

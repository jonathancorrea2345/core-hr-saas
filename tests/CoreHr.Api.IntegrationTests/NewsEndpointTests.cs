using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CoreHr.Api.IntegrationTests.Mail;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Application.Mail;
using CoreHr.Contracts.Authentication;
using CoreHr.Contracts.News;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Auditing;
using CoreHr.Domain.Companies;
using CoreHr.Domain.News;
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

/// <summary>The Company Admin publishes, edits and deletes the news of its company; every account of the company reads them.</summary>
public sealed class NewsEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Path = "/news";
    private const string Password = "Correct-Horse-9";
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 15, 0, 0, TimeSpan.Zero);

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

    // ---- Publish and read

    [Fact]
    public async Task The_company_admin_publishes_and_every_account_of_the_company_reads_it()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);

        var response = await admin.PostAsJsonAsync(Path, new NewsRequest("  Office closed ", "Friday\r\nis a holiday"));
        var created = await response.Content.ReadFromJsonAsync<NewsResponse>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"{Path}/{created!.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal(("Office closed", "Friday\nis a holiday", 1, false), (created.Title, created.Body, created.Version, created.HasImage));

        foreach (var role in new[] { AccountRole.CompanyAdmin, AccountRole.Hr, AccountRole.Manager, AccountRole.Employee })
        {
            var reader = role == AccountRole.CompanyAdmin ? admin : await SignedInAsync(role, company);

            var listed = await reader.GetFromJsonAsync<NewsListResponse>(Path);
            var one = await reader.GetFromJsonAsync<NewsResponse>($"{Path}/{created.Id}");

            Assert.Equal([created.Id], listed!.Items.Select(item => item.Id));
            // The database keeps microseconds, so the moments are compared to the second.
            Assert.Equal((created.Id, created.Title, created.Body, created.Version), (one!.Id, one.Title, one.Body, one.Version));
            Assert.True((created.CreatedAt - one.CreatedAt).Duration() < TimeSpan.FromSeconds(1));
        }
    }

    [Fact]
    public async Task The_list_comes_in_pages_of_twenty_with_the_newest_first()
    {
        var admin = await AdminAsync();
        var ids = new List<Guid>();
        for (var number = 1; number <= 21; number++)
        {
            ids.Add((await CreateAsync(admin, $"News {number}")).Id);
        }

        var first = await admin.GetFromJsonAsync<NewsListResponse>(Path);
        var second = await admin.GetFromJsonAsync<NewsListResponse>($"{Path}?page=2");

        Assert.Equal((21, 1, 20), (first!.Total, first.Page, first.PageSize));
        Assert.Equal(Enumerable.Reverse(ids).Take(20), first.Items.Select(item => item.Id));
        Assert.Equal([ids[0]], second!.Items.Select(item => item.Id));
    }

    [Fact]
    public async Task A_list_carries_the_beginning_of_the_text_and_the_news_the_whole_of_it()
    {
        var admin = await AdminAsync();
        var body = new string('a', 150) + new string('b', 150);
        var created = await CreateAsync(admin, "Long", body);

        var listed = (await admin.GetFromJsonAsync<NewsListResponse>(Path))!.Items.Single();
        var one = await admin.GetFromJsonAsync<NewsResponse>($"{Path}/{created.Id}");

        Assert.Equal(body[..200], listed.Excerpt);
        Assert.True(listed.Truncated);
        Assert.Equal(body, one!.Body);
    }

    [Fact]
    public async Task A_text_of_exactly_the_excerpt_length_is_not_truncated_and_one_more_character_is()
    {
        var admin = await AdminAsync();
        await CreateAsync(admin, "Exact", new string('e', 200));
        await CreateAsync(admin, "Over", new string('o', 201));

        var listed = (await admin.GetFromJsonAsync<NewsListResponse>(Path))!.Items.ToDictionary(item => item.Title, item => item.Truncated);

        Assert.Equal((false, true), (listed["Exact"], listed["Over"]));
    }

    [Fact]
    public async Task A_short_text_is_the_whole_excerpt()
    {
        var admin = await AdminAsync();
        await CreateAsync(admin, "Short", "Just this.");

        var listed = (await admin.GetFromJsonAsync<NewsListResponse>(Path))!.Items.Single();

        Assert.Equal(("Just this.", false), (listed.Excerpt, listed.Truncated));
    }

    [Fact]
    public async Task The_news_of_another_company_is_never_seen_or_changed()
    {
        var mine = await AdminAsync();
        var theirs = await AdminAsync();
        var other = await CreateAsync(theirs, "Theirs");
        await CreateAsync(mine, "Mine");

        var listed = await mine.GetFromJsonAsync<NewsListResponse>(Path);
        var read = await mine.GetAsync($"{Path}/{other.Id}");
        var edited = await mine.PutAsJsonAsync($"{Path}/{other.Id}", new NewsRequest("Taken", "Over", other.Version));
        var deleted = await mine.DeleteAsync($"{Path}/{other.Id}");

        Assert.Equal(["Mine"], listed!.Items.Select(item => item.Title));
        Assert.Equal(
            [HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound],
            [read.StatusCode, edited.StatusCode, deleted.StatusCode]);
        Assert.Equal("Theirs", (await theirs.GetFromJsonAsync<NewsResponse>($"{Path}/{other.Id}"))!.Title);
    }

    // ---- Edit and delete

    [Fact]
    public async Task The_company_admin_edits_with_the_version_it_read()
    {
        var admin = await AdminAsync();
        var created = await CreateAsync(admin, "Old", "Old text");

        var edited = await admin.PutAsJsonAsync($"{Path}/{created.Id}", new NewsRequest("New", "New text", created.Version));
        var one = await admin.GetFromJsonAsync<NewsResponse>($"{Path}/{created.Id}");

        Assert.Equal(HttpStatusCode.NoContent, edited.StatusCode);
        Assert.Equal(("New", "New text", 2), (one!.Title, one.Body, one.Version));
        // The creation moment stays; the database keeps microseconds, so it is compared to the second.
        Assert.True((created.CreatedAt - one.CreatedAt).Duration() < TimeSpan.FromSeconds(1));
        Assert.True(one.UpdatedAt >= one.CreatedAt);
    }

    [Fact]
    public async Task Editing_with_a_version_that_changed_is_a_conflict_and_changes_nothing()
    {
        var admin = await AdminAsync();
        var created = await CreateAsync(admin, "Title", "Text");
        await admin.PutAsJsonAsync($"{Path}/{created.Id}", new NewsRequest("Second", "Text", created.Version));

        var late = await admin.PutAsJsonAsync($"{Path}/{created.Id}", new NewsRequest("Late", "Text", created.Version));

        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        Assert.Equal(NewsProblem.StaleTitle, await TitleAsync(late));
        Assert.Equal("Second", (await admin.GetFromJsonAsync<NewsResponse>($"{Path}/{created.Id}"))!.Title);
    }

    [Fact]
    public async Task Two_edits_with_the_same_version_cannot_both_win()
    {
        var admin = await AdminAsync();
        var created = await CreateAsync(admin, "Title", "Text");

        var answers = await Task.WhenAll(Enumerable.Range(1, 6).Select(number =>
            admin.PutAsJsonAsync($"{Path}/{created.Id}", new NewsRequest($"Edit {number}", "Text", created.Version))));

        Assert.Equal(1, answers.Count(answer => answer.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(5, answers.Count(answer => answer.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(2, (await admin.GetFromJsonAsync<NewsResponse>($"{Path}/{created.Id}"))!.Version);
    }

    [Fact]
    public async Task Editing_with_the_same_text_changes_nothing_and_is_not_audited()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var created = await CreateAsync(admin, "Title", "Text");

        var same = await admin.PutAsJsonAsync($"{Path}/{created.Id}", new NewsRequest(" Title ", "Text", created.Version));

        Assert.Equal(HttpStatusCode.NoContent, same.StatusCode);
        Assert.Equal(1, (await admin.GetFromJsonAsync<NewsResponse>($"{Path}/{created.Id}"))!.Version);
        Assert.Equal([AuditEntry.NewsCreated], (await EntriesAsync(company)).Select(entry => entry.Action));
    }

    [Theory]
    [InlineData("", "Text", "title")]
    [InlineData("   ", "Text", "title")]
    [InlineData("Two\nlines", "Text", "title")]
    [InlineData("Title", "", "body")]
    [InlineData("Title", "bell\u0007", "body")]
    public async Task A_text_that_is_not_valid_is_refused_naming_the_field(string title, string body, string field)
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var created = await CreateAsync(admin, "Title", "Text");

        var onCreate = await admin.PostAsJsonAsync(Path, new NewsRequest(title, body));
        var onEdit = await admin.PutAsJsonAsync($"{Path}/{created.Id}", new NewsRequest(title, body, created.Version));

        foreach (var response in new[] { onCreate, onEdit })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal([field], (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys);
        }

        Assert.Single((await admin.GetFromJsonAsync<NewsListResponse>(Path))!.Items);
        Assert.Equal([AuditEntry.NewsCreated], (await EntriesAsync(company)).Select(entry => entry.Action));
    }

    [Fact]
    public async Task The_limits_of_the_text_are_120_characters_for_the_title_and_5000_for_the_body()
    {
        var admin = await AdminAsync();

        var atTheLimit = await admin.PostAsJsonAsync(Path, new NewsRequest(new string('t', 120), new string('b', 5000)));
        var tooLong = await admin.PostAsJsonAsync(Path, new NewsRequest(new string('t', 121), new string('b', 5001)));

        Assert.Equal(HttpStatusCode.Created, atTheLimit.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(
            ["title", "body"], (await tooLong.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys);
    }

    [Fact]
    public async Task Editing_without_the_version_is_refused()
    {
        var admin = await AdminAsync();
        var created = await CreateAsync(admin, "Title", "Text");

        var response = await admin.PutAsJsonAsync($"{Path}/{created.Id}", new NewsRequest("New", "Text"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["version"], (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys);
    }

    [Fact]
    public async Task Deleting_removes_the_news_for_good_and_its_image_with_it()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var created = await CreateAsync(admin, "Gone");
        await AddImageAsync(company, created.Id);
        Assert.True((await admin.GetFromJsonAsync<NewsResponse>($"{Path}/{created.Id}"))!.HasImage);

        var deleted = await admin.DeleteAsync($"{Path}/{created.Id}");
        var again = await admin.DeleteAsync($"{Path}/{created.Id}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Path}/{created.Id}")).StatusCode);
        Assert.Equal(0L, await CountAsync($"SELECT count(*) FROM news_images WHERE tenant_id = '{company.Id}'"));
    }

    [Fact]
    public async Task The_list_says_which_news_have_an_image()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var plain = await CreateAsync(admin, "Plain");
        var pictured = await CreateAsync(admin, "Pictured");
        await AddImageAsync(company, pictured.Id);

        var listed = (await admin.GetFromJsonAsync<NewsListResponse>(Path))!.Items.ToDictionary(item => item.Id, item => item.HasImage);

        Assert.Equal((false, true), (listed[plain.Id], listed[pictured.Id]));
    }

    // ---- Who may do what

    [Theory]
    [InlineData(AccountRole.Hr)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Employee)]
    public async Task Only_the_company_admin_writes(AccountRole role)
    {
        var company = await CreateCompanyAdminCompanyAsync();
        var created = await CreateAsync(company.Admin, "Title", "Text");
        var client = await SignedInAsync(role, company.Company);

        var create = await client.PostAsJsonAsync(Path, new NewsRequest("Mine", "Text"));
        var edit = await client.PutAsJsonAsync($"{Path}/{created.Id}", new NewsRequest("Mine", "Text", created.Version));
        var delete = await client.DeleteAsync($"{Path}/{created.Id}");

        Assert.All([create, edit, delete], response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));
        Assert.Equal(("Title", 1), (
            (await company.Admin.GetFromJsonAsync<NewsResponse>($"{Path}/{created.Id}"))!.Title,
            (await company.Admin.GetFromJsonAsync<NewsListResponse>(Path))!.Total));
    }

    [Fact]
    public async Task The_platform_admin_and_whoever_is_not_signed_in_get_nothing()
    {
        var company = await CreateCompanyAdminCompanyAsync();
        var created = await CreateAsync(company.Admin, "Title", "Text");
        var platform = await SignedInAsync(AccountRole.PlatformAdmin, null);
        var anonymous = _api.CreateClient();

        foreach (var (client, status) in new[] { (platform, HttpStatusCode.Forbidden), (anonymous, HttpStatusCode.Unauthorized) })
        {
            Assert.Equal(status, (await client.GetAsync(Path)).StatusCode);
            Assert.Equal(status, (await client.GetAsync($"{Path}/{created.Id}")).StatusCode);
            Assert.Equal(status, (await client.PostAsJsonAsync(Path, new NewsRequest("A", "B"))).StatusCode);
            Assert.Equal(status, (await client.PutAsJsonAsync($"{Path}/{created.Id}", new NewsRequest("A", "B", 1))).StatusCode);
            Assert.Equal(status, (await client.DeleteAsync($"{Path}/{created.Id}")).StatusCode);
        }
    }

    // ---- Audit

    [Fact]
    public async Task Creating_editing_and_deleting_are_audited_without_the_content()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var created = await CreateAsync(admin, "Secret title", "Secret text");
        await admin.PutAsJsonAsync($"{Path}/{created.Id}", new NewsRequest("Other title", "Other text", created.Version));
        await admin.DeleteAsync($"{Path}/{created.Id}");

        var entries = await EntriesAsync(company);

        Assert.Equal([AuditEntry.NewsCreated, AuditEntry.NewsEdited, AuditEntry.NewsDeleted], entries.Select(entry => entry.Action));
        Assert.All(entries, entry =>
        {
            Assert.Equal(created.Id, entry.SubjectId);
            Assert.Equal((null, null, null), (entry.Field, entry.OldValue, entry.NewValue));
            Assert.NotEqual(Guid.Empty, entry.AccountId);
        });
    }

    [Fact]
    public async Task A_rejected_action_leaves_no_audit_entry()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var created = await CreateAsync(admin, "Title", "Text");

        await admin.PutAsJsonAsync($"{Path}/{created.Id}", new NewsRequest("", "Text", created.Version));
        await admin.PutAsJsonAsync($"{Path}/{created.Id}", new NewsRequest("New", "Text", 99));
        await admin.DeleteAsync($"{Path}/{Guid.NewGuid()}");

        Assert.Equal([AuditEntry.NewsCreated], (await EntriesAsync(company)).Select(entry => entry.Action));
    }

    // ---- Helpers

    private async Task<(Company Company, HttpClient Admin)> CreateCompanyAdminCompanyAsync()
    {
        var company = await CreateCompanyAsync();

        return (company, await SignedInAsync(AccountRole.CompanyAdmin, company));
    }

    private async Task<HttpClient> AdminAsync() =>
        await SignedInAsync(AccountRole.CompanyAdmin, await CreateCompanyAsync());

    private static async Task<NewsResponse> CreateAsync(HttpClient client, string title, string body = "Text")
    {
        var response = await client.PostAsJsonAsync(Path, new NewsRequest(title, body));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<NewsResponse>())!;
    }

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ProblemDetails>())?.Title;

    private async Task AddImageAsync(Company company, Guid newsId)
    {
        await using var context = database.CreateAppContext(company.Id);
        context.Add(NewsImage.Create(company.Id, newsId, NewsImage.Png, [1, 2, 3], Now));
        await context.SaveChangesAsync();
    }

    private async Task<List<AuditEntry>> EntriesAsync(Company company)
    {
        await using var context = database.CreateAppContext(company.Id);

        // The ids are time ordered, so this is the order in which the changes were made.
        return await context.AuditEntries.OrderBy(entry => entry.OccurredAt).ThenBy(entry => entry.Id).ToListAsync();
    }

    private async Task<long> CountAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);

        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<Company> CreateCompanyAsync()
    {
        var company = Company.Create($"news-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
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

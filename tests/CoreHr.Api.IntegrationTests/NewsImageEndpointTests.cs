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

/// <summary>The Company Admin puts one image on a piece of news; every account of the company sees it.</summary>
public sealed class NewsImageEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private const int OneMegabyte = 1024 * 1024;
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 15, 0, 0, TimeSpan.Zero);
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegHeader = [0xFF, 0xD8, 0xFF, 0xE0];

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

    // ---- Put, see, replace and remove

    [Fact]
    public async Task The_company_admin_puts_an_image_and_every_account_of_the_company_sees_it()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var news = await CreateNewsAsync(admin);
        var png = Image(PngHeader, 100 * 1024);

        var put = await PutAsync(admin, news.Id, png);

        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        foreach (var role in new[] { AccountRole.CompanyAdmin, AccountRole.Hr, AccountRole.Manager, AccountRole.Employee })
        {
            var reader = role == AccountRole.CompanyAdmin ? admin : await SignedInAsync(role, company);

            var response = await reader.GetAsync($"/news/{news.Id}/image");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.NotNull(response.Headers.ETag);
            Assert.Equal(png, await response.Content.ReadAsByteArrayAsync());
            Assert.True((await reader.GetFromJsonAsync<NewsResponse>($"/news/{news.Id}"))!.HasImage);
        }
    }

    [Fact]
    public async Task The_type_comes_from_the_content_and_not_from_what_the_sender_declares()
    {
        var admin = await AdminAsync();
        var news = await CreateNewsAsync(admin);
        var content = new ByteArrayContent(Image(PngHeader, 1000));
        content.Headers.ContentType = new MediaTypeHeaderValue("text/html");

        var put = await admin.PutAsync($"/news/{news.Id}/image", content);
        var read = await admin.GetAsync($"/news/{news.Id}/image");

        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        Assert.Equal("image/png", read.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_new_image_replaces_the_old_one_and_only_one_is_kept()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var news = await CreateNewsAsync(admin);
        await PutAsync(admin, news.Id, Image(PngHeader, 500));
        var jpeg = Image(JpegHeader, 700);

        var put = await PutAsync(admin, news.Id, jpeg);
        var read = await admin.GetAsync($"/news/{news.Id}/image");

        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        Assert.Equal("image/jpeg", read.Content.Headers.ContentType?.MediaType);
        Assert.Equal(jpeg, await read.Content.ReadAsByteArrayAsync());
        Assert.Equal(1L, await CountAsync($"SELECT count(*) FROM news_images WHERE tenant_id = '{company.Id}'"));
    }

    [Fact]
    public async Task Removing_the_image_leaves_the_news_without_one_and_removing_none_is_fine()
    {
        var admin = await AdminAsync();
        var news = await CreateNewsAsync(admin);
        await PutAsync(admin, news.Id, Image(PngHeader, 500));

        var first = await admin.DeleteAsync($"/news/{news.Id}/image");
        var second = await admin.DeleteAsync($"/news/{news.Id}/image");

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (first.StatusCode, second.StatusCode));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/news/{news.Id}/image")).StatusCode);
        Assert.False((await admin.GetFromJsonAsync<NewsResponse>($"/news/{news.Id}"))!.HasImage);
    }

    [Fact]
    public async Task Putting_or_removing_an_image_does_not_change_the_version_of_the_text()
    {
        var admin = await AdminAsync();
        var news = await CreateNewsAsync(admin);

        await PutAsync(admin, news.Id, Image(PngHeader, 500));
        await admin.DeleteAsync($"/news/{news.Id}/image");

        Assert.Equal(1, (await admin.GetFromJsonAsync<NewsResponse>($"/news/{news.Id}"))!.Version);
    }

    [Fact]
    public async Task A_browser_that_holds_the_image_is_told_it_has_not_changed_until_it_does()
    {
        var admin = await AdminAsync();
        var news = await CreateNewsAsync(admin);
        await PutAsync(admin, news.Id, Image(PngHeader, 500));
        var etag = (await admin.GetAsync($"/news/{news.Id}/image")).Headers.ETag!;
        using var again = new HttpRequestMessage(HttpMethod.Get, $"/news/{news.Id}/image");
        again.Headers.IfNoneMatch.Add(etag);

        var notModified = await admin.SendAsync(again);
        await Task.Delay(20);
        await PutAsync(admin, news.Id, Image(JpegHeader, 600));
        var changed = await admin.GetAsync($"/news/{news.Id}/image");

        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.NotEqual(etag, changed.Headers.ETag);
    }

    // ---- What is accepted

    [Fact]
    public async Task What_is_not_a_jpeg_or_png_is_refused_whatever_it_is_called()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var news = await CreateNewsAsync(admin);
        byte[][] refused =
        [
            "<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>"u8.ToArray(),
            "GIF89a\x01\x00\x01\x00"u8.ToArray(),
            "this is imagen.png, honest"u8.ToArray(),
            [],
        ];

        foreach (var body in refused)
        {
            var response = await PutAsync(admin, news.Id, body);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(NewsProblem.ImageNotAnImageTitle, await TitleAsync(response));
        }

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/news/{news.Id}/image")).StatusCode);
        Assert.Equal([AuditEntry.NewsCreated], (await EntriesAsync(company)).Select(entry => entry.Action));
    }

    [Fact]
    public async Task An_image_of_exactly_one_megabyte_is_kept_and_one_byte_more_is_refused()
    {
        var admin = await AdminAsync();
        var news = await CreateNewsAsync(admin);

        var atTheLimit = await PutAsync(admin, news.Id, Image(PngHeader, OneMegabyte));
        var tooLarge = await PutAsync(admin, news.Id, Image(JpegHeader, OneMegabyte + 1));

        Assert.Equal(HttpStatusCode.NoContent, atTheLimit.StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);
        Assert.Equal(NewsProblem.ImageTooLargeTitle, await TitleAsync(tooLarge));
        Assert.Equal("image/png", (await admin.GetAsync($"/news/{news.Id}/image")).Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_body_that_does_not_say_its_size_is_refused_too_once_it_passes_the_limit()
    {
        var admin = await AdminAsync();
        var news = await CreateNewsAsync(admin);
        var content = new StreamContent(new MemoryStream(Image(PngHeader, OneMegabyte + 5000)));

        var response = await admin.PutAsync($"/news/{news.Id}/image", content);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    // ---- Who may do what

    [Theory]
    [InlineData(AccountRole.Hr)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Employee)]
    public async Task Only_the_company_admin_puts_or_removes_an_image(AccountRole role)
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var news = await CreateNewsAsync(admin);
        await PutAsync(admin, news.Id, Image(PngHeader, 500));
        var client = await SignedInAsync(role, company);

        var put = await PutAsync(client, news.Id, Image(JpegHeader, 500));
        var delete = await client.DeleteAsync($"/news/{news.Id}/image");

        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (put.StatusCode, delete.StatusCode));
        Assert.Equal("image/png", (await client.GetAsync($"/news/{news.Id}/image")).Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task The_platform_admin_and_whoever_is_not_signed_in_get_no_image()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var news = await CreateNewsAsync(admin);
        await PutAsync(admin, news.Id, Image(PngHeader, 500));
        var platform = await SignedInAsync(AccountRole.PlatformAdmin, null);

        foreach (var (client, status) in new[] { (platform, HttpStatusCode.Forbidden), (_api.CreateClient(), HttpStatusCode.Unauthorized) })
        {
            Assert.Equal(status, (await client.GetAsync($"/news/{news.Id}/image")).StatusCode);
            Assert.Equal(status, (await PutAsync(client, news.Id, Image(PngHeader, 500))).StatusCode);
            Assert.Equal(status, (await client.DeleteAsync($"/news/{news.Id}/image")).StatusCode);
        }
    }

    [Fact]
    public async Task The_image_of_another_company_or_of_news_that_does_not_exist_is_not_found()
    {
        var mine = await AdminAsync();
        var theirs = await AdminAsync();
        var other = await CreateNewsAsync(theirs);
        await PutAsync(theirs, other.Id, Image(PngHeader, 500));

        foreach (var id in new[] { other.Id, Guid.NewGuid() })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await mine.GetAsync($"/news/{id}/image")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await PutAsync(mine, id, Image(JpegHeader, 500))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await mine.DeleteAsync($"/news/{id}/image")).StatusCode);
        }

        Assert.Equal("image/png", (await theirs.GetAsync($"/news/{other.Id}/image")).Content.Headers.ContentType?.MediaType);
    }

    // ---- Audit

    [Fact]
    public async Task Changing_or_removing_the_image_is_audited_as_an_edit_without_the_image()
    {
        var company = await CreateCompanyAsync();
        var admin = await SignedInAsync(AccountRole.CompanyAdmin, company);
        var news = await CreateNewsAsync(admin);
        await PutAsync(admin, news.Id, Image(PngHeader, 500));
        await admin.DeleteAsync($"/news/{news.Id}/image");
        await admin.DeleteAsync($"/news/{news.Id}/image");

        var entries = await EntriesAsync(company);

        Assert.Equal([AuditEntry.NewsCreated, AuditEntry.NewsEdited, AuditEntry.NewsEdited], entries.Select(entry => entry.Action));
        Assert.All(entries, entry =>
        {
            Assert.Equal(news.Id, entry.SubjectId);
            Assert.Equal((null, null, null), (entry.Field, entry.OldValue, entry.NewValue));
        });
    }

    // ---- Helpers

    private static byte[] Image(byte[] header, int size)
    {
        var data = new byte[size];
        header.CopyTo(data, 0);

        return data;
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, Guid newsId, byte[] data) =>
        client.PutAsync($"/news/{newsId}/image", new ByteArrayContent(data));

    private async Task<HttpClient> AdminAsync() =>
        await SignedInAsync(AccountRole.CompanyAdmin, await CreateCompanyAsync());

    private static async Task<NewsResponse> CreateNewsAsync(HttpClient admin)
    {
        var response = await admin.PostAsJsonAsync("/news", new NewsRequest("Title", "Text"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<NewsResponse>())!;
    }

    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ProblemDetails>())?.Title;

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

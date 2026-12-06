using System.Net;
using System.Net.Http.Json;
using CoreHr.Api.IntegrationTests.Mail;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Application.Mail;
using CoreHr.Contracts.Authentication;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Api.IntegrationTests;

/// <summary>Asking for a new password: what is mailed, to whom, and what the answer gives away (nothing).</summary>
public sealed class ForgotPasswordEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private const string WebBaseUrl = "https://web.example";
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);

    private readonly CapturingMailSender _mail = new();
    private WebApplicationFactory<Program> _api = null!;

    public Task InitializeAsync()
    {
        _api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString)
            .UseSetting("Web:BaseUrl", WebBaseUrl)
            .ConfigureTestServices(services => services.AddSingleton<IMailSender>(_mail)));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task An_existing_account_gets_one_mail_with_a_link_to_the_web()
    {
        var email = await CreateAccountAsync(AccountRole.Employee, await CreateCompanyAsync("en"));

        var response = await AskAsync(email);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var mail = Assert.Single(_mail.Sent);
        Assert.Equal(email, mail.To);
        var link = LinkIn(mail);
        Assert.StartsWith($"{WebBaseUrl}/reset-password?", link.GetLeftPart(UriPartial.Path) + "?");
        var query = System.Web.HttpUtility.ParseQueryString(link.Query);
        Assert.Equal(email, query["email"]);
        Assert.False(string.IsNullOrWhiteSpace(query["token"]));
    }

    [Fact]
    public async Task The_answer_is_the_same_for_an_unknown_email_and_no_mail_is_sent()
    {
        var known = await CreateAccountAsync(AccountRole.Employee, await CreateCompanyAsync("en"));

        var existing = await AskAsync(known);
        var unknown = await AskAsync($"nobody-{Guid.NewGuid():N}@example.com");

        Assert.Single(_mail.Sent);
        Assert.Equal(existing.StatusCode, unknown.StatusCode);
        Assert.Equal(await existing.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
        Assert.Equal(existing.Content.Headers.ContentType, unknown.Content.Headers.ContentType);
    }

    [Fact]
    public async Task A_suspended_company_gets_the_same_answer_and_no_mail()
    {
        var company = await CreateCompanyAsync("en");
        var email = await CreateAccountAsync(AccountRole.CompanyAdmin, company);
        await SuspendAsync(company);

        var response = await AskAsync(email);
        var reference = await AskAsync($"nobody-{Guid.NewGuid():N}@example.com");

        Assert.Empty(_mail.Sent);
        Assert.Equal(reference.StatusCode, response.StatusCode);
        Assert.Equal(await reference.Content.ReadAsStringAsync(), await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_platform_admin_gets_the_mail_in_spanish()
    {
        var email = await CreateAccountAsync(AccountRole.PlatformAdmin, null);

        var response = await AskAsync(email);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var mail = Assert.Single(_mail.Sent);
        Assert.Equal(email, mail.To);
        Assert.Equal("Recupera tu contraseña de Core HR", mail.Subject);
        Assert.Contains("contraseña", mail.Body);
    }

    [Theory]
    [InlineData("en", "Reset your Core HR password", "password")]
    [InlineData("es", "Recupera tu contraseña de Core HR", "contraseña")]
    public async Task The_mail_is_in_the_default_language_of_the_company(string language, string subject, string bodyWord)
    {
        var email = await CreateAccountAsync(AccountRole.Employee, await CreateCompanyAsync(language));

        await AskAsync(email);

        var mail = Assert.Single(_mail.Sent);
        Assert.Equal(subject, mail.Subject);
        Assert.Contains(bodyWord, mail.Body);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-email")]
    [InlineData("two@example.com, other@example.com")]
    public async Task A_missing_or_malformed_email_is_rejected_and_nothing_is_sent(string email)
    {
        var response = await AskAsync(email);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_mail.Sent);
    }

    [Fact]
    public async Task A_mail_that_cannot_be_sent_does_not_change_the_answer()
    {
        var email = await CreateAccountAsync(AccountRole.Employee, await CreateCompanyAsync("en"));
        var reference = await AskAsync($"nobody-{Guid.NewGuid():N}@example.com");
        _mail.Failure = new InvalidOperationException("The mail server is down.");

        var response = await AskAsync(email);

        Assert.Equal(reference.StatusCode, response.StatusCode);
        Assert.Equal(await reference.Content.ReadAsStringAsync(), await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_link_points_at_the_configured_web_whatever_host_the_request_names()
    {
        var email = await CreateAccountAsync(AccountRole.Employee, await CreateCompanyAsync("en"));
        var client = _api.CreateClient();
        client.DefaultRequestHeaders.Host = "evil.example";
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", "evil.example");

        await client.PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest(email));

        var link = LinkIn(Assert.Single(_mail.Sent));
        Assert.Equal(new Uri(WebBaseUrl).Host, link.Host);
        Assert.DoesNotContain("evil.example", _mail.Sent[0].Body);
    }

    [Fact]
    public async Task The_email_is_found_whatever_its_case_and_spaces()
    {
        var email = await CreateAccountAsync(AccountRole.Employee, await CreateCompanyAsync("en"));

        await AskAsync($"  {email.ToUpperInvariant()} ");

        Assert.Equal(email, Assert.Single(_mail.Sent).To);
    }

    // ---- Helpers

    private Task<HttpResponseMessage> AskAsync(string email) =>
        _api.CreateClient().PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest(email));

    private static Uri LinkIn(OutgoingMail mail)
    {
        var line = mail.Body.Split('\n').Select(text => text.Trim()).Single(text => text.StartsWith("https://", StringComparison.Ordinal));

        return new Uri(line);
    }

    private async Task<Company> CreateCompanyAsync(string language)
    {
        var company = Company.Create($"forgot-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", language, Now);
        await using var context = database.CreateAppContext(company.Id);
        context.Add(company);
        await context.SaveChangesAsync();

        return company;
    }

    private async Task SuspendAsync(Company company)
    {
        await using var context = database.CreateAppContext(company.Id);
        context.Companies.Single().Suspend();
        await context.SaveChangesAsync();
    }

    private async Task<string> CreateAccountAsync(AccountRole role, Company? company)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";

        using var scope = _api.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = company?.Id;
        var created = await scope.ServiceProvider.GetRequiredService<UserManager<Account>>()
            .CreateAsync(Account.Create(email, role, company?.Id), Password);
        Assert.True(created.Succeeded);

        return email;
    }
}

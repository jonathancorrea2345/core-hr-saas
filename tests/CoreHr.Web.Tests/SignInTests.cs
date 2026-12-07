using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace CoreHr.Web.Tests;

public partial class SignInTests
{
    private const string ApiToken = "api-token-value-1234567890";

    [Theory]
    [InlineData("es", "Iniciar sesión", "Correo electrónico", "Contraseña")]
    [InlineData("en", "Sign in", "Email", "Password")]
    public async Task The_sign_in_page_is_shown_in_the_requested_language(
        string language, string title, string email, string password)
    {
        await using var web = CreateWeb();
        var client = CreateClient(web, language);

        var page = await GetAsync(client, "/login");

        Assert.Contains(title, page);
        Assert.Contains(email, page);
        Assert.Contains(password, page);
        Assert.Contains("name=\"password\"", page);
        Assert.Contains("type=\"password\"", page);
    }

    [Fact]
    public async Task Valid_credentials_open_the_account_page_with_the_account_data()
    {
        await using var web = CreateWeb();
        var client = CreateClient(web, "en");

        var response = await SignInAsync(client, "admin@andina.example", "correct");
        var account = await GetAsync(client, "/account");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account", response.Headers.Location!.OriginalString);
        Assert.Contains("admin@andina.example", account);
        Assert.Contains("Company Admin", account);
        Assert.Contains("Andina Foods", account);
    }

    [Fact]
    public async Task The_platform_admin_has_no_company_on_the_account_page()
    {
        await using var web = CreateWeb();
        var client = CreateClient(web, "en");

        await SignInAsync(client, "platform@corehr.example", "correct");
        var account = await GetAsync(client, "/account");

        Assert.Contains("platform@corehr.example", account);
        Assert.Contains("Platform Admin", account);
        Assert.DoesNotContain("Andina Foods", account);
    }

    [Theory]
    [InlineData("unknown@corehr.example", "correct")]
    [InlineData("admin@andina.example", "wrong")]
    public async Task Rejected_credentials_give_the_same_answer_and_no_session(string email, string password)
    {
        await using var web = CreateWeb();
        var client = CreateClient(web, "en");

        var response = await SignInAsync(client, email, password);
        var login = await GetAsync(client, response.Headers.Location!.OriginalString);
        var account = await GetFollowingAsync(client, "/account");

        Assert.Equal("/login?error=invalid", response.Headers.Location!.OriginalString);
        Assert.Contains("The credentials are not valid.", login);
        Assert.Equal("/login", account.Path);
    }

    [Fact]
    public async Task An_unreachable_api_says_so_without_opening_a_session()
    {
        await using var web = CreateWeb(unreachable: true);
        var client = CreateClient(web, "en");

        var response = await SignInAsync(client, "admin@andina.example", "correct");
        var login = await GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/login?error=unavailable", response.Headers.Location!.OriginalString);
        Assert.Contains("The service is unavailable. Try again later.", login);
    }

    [Fact]
    public async Task A_reply_that_is_not_json_counts_as_an_unavailable_service()
    {
        await using var web = CreateWeb();
        var client = CreateClient(web, "en");

        var response = await SignInAsync(client, "html@corehr.example", "correct");

        Assert.Equal("/login?error=unavailable", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task The_account_page_asks_to_sign_in_when_there_is_no_session()
    {
        await using var web = CreateWeb();
        var client = CreateClient(web, "en");

        var response = await client.GetAsync("/account");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/login", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Signing_out_closes_the_session()
    {
        await using var web = CreateWeb();
        var client = CreateClient(web, "en");
        await SignInAsync(client, "admin@andina.example", "correct");
        var account = await GetAsync(client, "/account");

        var response = await PostFormAsync(client, "/account", "/logout", []);
        var after = await GetFollowingAsync(client, "/account");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/login", after.Path);
        Assert.Contains("admin@andina.example", account);
    }

    [Fact]
    public async Task The_session_cookie_is_http_only_secure_and_hides_the_api_token()
    {
        await using var web = CreateWeb();
        var client = CreateClient(web, "en");

        var response = await SignInAsync(client, "admin@andina.example", "correct");

        var cookie = response.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith(".CoreHr.Session=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(ApiToken, cookie);
    }

    [Theory]
    [InlineData("https://example.com", "/account")]
    [InlineData("//example.com", "/account")]
    [InlineData("/account", "/account")]
    [InlineData("/logout", "/account")]
    [InlineData("/login?error=invalid", "/account")]
    public async Task The_return_address_must_be_local(string returnUrl, string expected)
    {
        await using var web = CreateWeb();
        var client = CreateClient(web, "en");

        var response = await SignInAsync(client, "admin@andina.example", "correct", returnUrl);

        Assert.Equal(expected, response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Posting_credentials_without_the_antiforgery_token_is_rejected()
    {
        await using var web = CreateWeb();
        var client = CreateClient(web, "en");

        var response = await client.PostAsync("/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["email"] = "admin@andina.example",
            ["password"] = "correct",
        }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_data_protection_keys_are_stored_where_configured()
    {
        var keys = Directory.CreateTempSubdirectory("corehr-web-keys-");
        try
        {
            await using var web = CreateWeb(keysPath: keys.FullName);
            var client = CreateClient(web, "en");

            await SignInAsync(client, "admin@andina.example", "correct");

            Assert.NotEmpty(keys.GetFiles("key-*.xml"));
        }
        finally
        {
            keys.Delete(recursive: true);
        }
    }

    private static Task<HttpResponseMessage> SignInAsync(
        HttpClient client, string email, string password, string? returnUrl = null)
    {
        var fields = new Dictionary<string, string> { ["email"] = email, ["password"] = password };
        if (returnUrl is not null)
        {
            fields["returnUrl"] = returnUrl;
        }

        return PostFormAsync(client, "/login", "/login", fields);
    }

    // Loads the page first, because the form carries the antiforgery token the endpoint requires.
    private static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client, string pagePath, string postPath, Dictionary<string, string> fields)
    {
        var page = await GetAsync(client, pagePath);
        var token = AntiforgeryToken().Match(page).Groups[1].Value;
        Assert.NotEmpty(token);
        fields["__RequestVerificationToken"] = token;

        return await client.PostAsync(postPath, new FormUrlEncodedContent(fields));
    }

    private static async Task<string> GetAsync(HttpClient client, string path) =>
        WebUtility.HtmlDecode((await GetFollowingAsync(client, path)).Body);

    // Clients do not follow redirects on their own, so the tests can read the first answer of a POST.
    private static async Task<(string Path, string Body)> GetFollowingAsync(HttpClient client, string path)
    {
        for (var hops = 0; hops < 5; hops++)
        {
            using var response = await client.GetAsync(path);
            if (response.StatusCode is not HttpStatusCode.Redirect)
            {
                return (path.Split('?')[0], await response.Content.ReadAsStringAsync());
            }

            path = response.Headers.Location!.OriginalString;
        }

        throw new InvalidOperationException("Too many redirects.");
    }

    private static HttpClient CreateClient(WebApplicationFactory<Program> web, string language)
    {
        var client = web.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
        });
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
        return client;
    }

    private static WebApplicationFactory<Program> CreateWeb(bool unreachable = false, string? keysPath = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Api:BaseUrl", "http://api.test");
            if (keysPath is not null)
            {
                builder.UseSetting("DataProtection:KeysPath", keysPath);
            }

            builder.ConfigureTestServices(services => services.ConfigureAll<HttpClientFactoryOptions>(options =>
                options.HttpMessageHandlerBuilderActions.Add(handler =>
                    handler.PrimaryHandler = new FakeApi(unreachable))));
        });

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();

    private sealed class FakeApi(bool unreachable) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (unreachable)
            {
                throw new HttpRequestException("Connection refused.");
            }

            var path = request.RequestUri!.AbsolutePath;
            if (path == "/auth/login")
            {
                var login = await request.Content!.ReadFromJsonAsync<Login>(token);
                if (login!.Email == "html@corehr.example")
                {
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>gateway</html>", System.Text.Encoding.UTF8, "text/html") };
                }

                var known = login!.Password == "correct" && (login.Email is "admin@andina.example" or "platform@corehr.example");
                return known
                    ? Json(new { tokenType = "Bearer", accessToken = ApiToken + ":" + login.Email, expiresIn = 3600 })
                    : new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            if (path == "/auth/me" && request.Headers.Authorization?.Parameter is { } bearer && bearer.StartsWith(ApiToken, StringComparison.Ordinal))
            {
                return bearer.EndsWith("platform@corehr.example", StringComparison.Ordinal)
                    ? Json(new { email = "platform@corehr.example", role = "PlatformAdmin", companyName = (string?)null })
                    : Json(new { email = "admin@andina.example", role = "CompanyAdmin", companyName = "Andina Foods" });
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

        private sealed record Login(string Email, string Password);
    }
}

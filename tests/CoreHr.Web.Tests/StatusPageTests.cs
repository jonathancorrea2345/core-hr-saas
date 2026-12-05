using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace CoreHr.Web.Tests;

public class StatusPageTests
{
    [Theory]
    [InlineData("es", HttpStatusCode.OK, "La API funciona correctamente")]
    [InlineData("en", HttpStatusCode.OK, "The API is working")]
    [InlineData("es", HttpStatusCode.ServiceUnavailable, "La API no está disponible")]
    [InlineData("en", HttpStatusCode.ServiceUnavailable, "The API is unavailable")]
    public async Task Home_shows_the_api_status_in_the_requested_language(
        string language, HttpStatusCode apiStatus, string expected)
    {
        await using var web = CreateWeb(() => new HttpResponseMessage(apiStatus));

        var page = await GetPageAsync(web, language);

        Assert.Contains(expected, page);
        Assert.Contains($"<html lang=\"{language}\"", page);
    }

    [Fact]
    public async Task Home_shows_unavailable_when_the_api_cannot_be_reached()
    {
        await using var web = CreateWeb(() => throw new HttpRequestException("Connection refused."));

        var page = await GetPageAsync(web, "en");

        Assert.Contains("The API is unavailable", page);
    }

    [Fact]
    public async Task The_chosen_language_is_remembered()
    {
        await using var web = CreateWeb(() => new HttpResponseMessage(HttpStatusCode.OK));
        var client = web.CreateClient();

        await client.GetAsync("/culture?culture=es&redirectUri=/");
        var page = WebUtility.HtmlDecode(await client.GetStringAsync("/"));

        Assert.Contains("La API funciona correctamente", page);
    }

    [Theory]
    [InlineData("/culture?culture=es&redirectUri=https://example.com")]
    [InlineData("/culture?culture=fr&redirectUri=/")]
    [InlineData("/culture?culture=es&redirectUri=/%09/example.com")]
    public async Task The_language_switch_rejects_external_redirects_and_unknown_languages(string url)
    {
        await using var web = CreateWeb(() => new HttpResponseMessage(HttpStatusCode.OK));
        var client = web.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task The_web_does_not_start_without_the_api_address()
    {
        await using var web = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseEnvironment("Production"));

        var error = Assert.Throws<InvalidOperationException>(() => web.CreateClient());

        Assert.Contains("Api:BaseUrl", error.Message);
    }

    private static async Task<string> GetPageAsync(WebApplicationFactory<Program> web, string language)
    {
        var client = web.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);

        return WebUtility.HtmlDecode(await client.GetStringAsync("/"));
    }

    private static WebApplicationFactory<Program> CreateWeb(Func<HttpResponseMessage> apiResponse) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("Api:BaseUrl", "http://api.test")
            .ConfigureTestServices(services => services.ConfigureAll<HttpClientFactoryOptions>(options =>
                options.HttpMessageHandlerBuilderActions.Add(handler =>
                    handler.PrimaryHandler = new FakeApi(apiResponse)))));

    private sealed class FakeApi(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(request.RequestUri!.AbsolutePath == "/health"
                ? respond()
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}

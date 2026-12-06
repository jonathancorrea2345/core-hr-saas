using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Web.Tests;

/// <summary>Which pages each role can open and what the menu offers it.</summary>
public class RoleAccessTests
{
    private const string Platform = "platform@corehr.example";
    private const string CompanyAdmin = "admin@andina.example";
    private const string Employee = "employee@andina.example";

    // The pages of each role arrive later, so the tests protect one endpoint per policy to see who gets in.
    private static WebHarness CreateHarness() => new(services =>
        services.AddTransient<IStartupFilter, ProtectedEndpoints>());

    [Theory]
    [InlineData("/probe/platform", Platform, true)]
    [InlineData("/probe/platform", CompanyAdmin, false)]
    [InlineData("/probe/platform", Employee, false)]
    [InlineData("/probe/company", CompanyAdmin, true)]
    [InlineData("/probe/company", Platform, false)]
    [InlineData("/probe/company", Employee, false)]
    public async Task Each_page_is_open_only_to_its_role(string path, string email, bool allowed)
    {
        await using var web = CreateHarness();
        var client = await web.SignedInAsync(email);

        var response = await client.GetAsync(path);

        if (allowed)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return;
        }

        // Another role is sent to the not-found page, which shows no data and does not reveal the page exists.
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/not-found", response.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("/probe/platform")]
    [InlineData("/probe/company")]
    public async Task Without_a_session_the_page_asks_to_sign_in(string path)
    {
        await using var web = CreateHarness();

        var response = await web.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/login", response.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData(Platform, new[] { "/companies", "/change-password" }, new[] { "/company\"" })]
    [InlineData(CompanyAdmin, new[] { "/company\"", "/change-password" }, new[] { "/companies" })]
    [InlineData(Employee, new[] { "/change-password" }, new[] { "/companies", "/company\"" })]
    public async Task The_menu_offers_only_what_the_role_can_use(string email, string[] offered, string[] hidden)
    {
        await using var web = CreateHarness();
        var client = await web.SignedInAsync(email);

        var page = await WebHarness.GetAsync(client, "/account");

        foreach (var link in offered)
        {
            Assert.Contains($"href=\"{link}", page);
        }

        foreach (var link in hidden)
        {
            Assert.DoesNotContain($"href=\"{link}", page);
        }
    }

    [Fact]
    public async Task Without_a_session_the_menu_offers_none_of_them()
    {
        await using var web = CreateHarness();

        var page = await WebHarness.GetAsync(web.CreateClient(), "/login");

        Assert.DoesNotContain("href=\"/companies", page);
        Assert.DoesNotContain("href=\"/company\"", page);
        Assert.DoesNotContain("href=\"/change-password", page);
        Assert.Contains("href=\"/login", page);
    }

    [Theory]
    [InlineData("en", "Companies", "Company settings", "Change password")]
    [InlineData("es", "Empresas", "Configuración de la empresa", "Cambiar contraseña")]
    public async Task The_menu_is_shown_in_the_requested_language(string language, string companies, string settings, string change)
    {
        await using var platform = CreateHarness();
        await using var company = CreateHarness();

        var platformPage = await WebHarness.GetAsync(await platform.SignedInAsync(Platform, language), "/account");
        var companyPage = await WebHarness.GetAsync(await company.SignedInAsync(CompanyAdmin, language), "/account");

        Assert.Contains(companies, platformPage);
        Assert.Contains(change, platformPage);
        Assert.Contains(settings, companyPage);
    }

    private sealed class ProtectedEndpoints : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseEndpoints(endpoints =>
            {
                endpoints.MapGet("/probe/platform", () => "ok").RequireAuthorization("PlatformAdmin");
                endpoints.MapGet("/probe/company", () => "ok").RequireAuthorization("CompanyAdmin");
            });
        };
    }
}

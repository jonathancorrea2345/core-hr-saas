using System.Net;
using CoreHr.Web.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Web.Tests;

/// <summary>How the web uses the session token against the API, and what it does when the API rejects the session.</summary>
public class ApiSessionTests
{
    private const string Pending = "new-admin@andina.example";

    // The pages that use the client arrive later, so the tests reach it through one endpoint of their own.
    private static WebHarness CreateHarness() => new(services =>
        services.AddTransient<IStartupFilter, ProbeEndpoint>());

    [Fact]
    public async Task The_client_sends_the_token_of_the_session_and_reports_success()
    {
        await using var web = CreateHarness();
        var client = await web.SignedInAsync("admin@andina.example");

        var status = await client.GetStringAsync("/probe/change-password");

        Assert.Equal("Success", status);
        var call = web.State.Calls.Last();
        Assert.Equal(("POST", "/auth/change-password"), (call.Method, call.Path));
        Assert.EndsWith(":admin@andina.example", call.Bearer);
    }

    [Fact]
    public async Task Without_a_session_the_client_does_not_call_the_api()
    {
        await using var web = CreateHarness();
        var client = web.CreateClient();

        var status = await client.GetStringAsync("/probe/change-password");

        Assert.Equal("SessionRejected", status);
        Assert.Empty(web.State.Calls);
    }

    [Fact]
    public async Task A_session_the_api_rejects_is_reported_as_rejected()
    {
        await using var web = CreateHarness();
        var client = await web.SignedInAsync("admin@andina.example");
        web.State.RejectedSessions.Add("admin@andina.example");

        Assert.Equal("SessionRejected", await client.GetStringAsync("/probe/change-password"));
    }

    [Fact]
    public async Task An_initial_password_that_is_pending_is_reported_apart()
    {
        await using var web = CreateHarness();
        var client = await web.SignedInAsync(Pending);
        web.State.Calls.Clear();

        // The account can change its password, but a call to anything else answers 403.
        Assert.Equal("PasswordChangePending", await (await client.PostAsync("/probe/other", null)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_refusal_for_the_role_is_not_taken_for_a_pending_password()
    {
        await using var web = CreateHarness();
        var client = await web.SignedInAsync("admin@andina.example");

        // A company admin may not list companies: the API answers 403 with no mention of the password.
        Assert.Equal("Forbidden", await (await client.PostAsync("/probe/other", null)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Data_the_api_does_not_accept_is_reported_with_its_reason()
    {
        await using var web = CreateHarness();
        var client = await web.SignedInAsync("admin@andina.example");

        var status = await client.GetStringAsync("/probe/change-password?current=wrong");

        Assert.Equal("Rejected: The password could not be changed. Incorrect password.", status);
    }

    [Fact]
    public async Task An_api_that_does_not_answer_is_reported_as_unavailable_and_keeps_the_session()
    {
        await using var web = CreateHarness();
        var client = await web.SignedInAsync("admin@andina.example");
        web.State.Unreachable = true;

        Assert.Equal("Unavailable", await client.GetStringAsync("/probe/change-password"));

        web.State.Unreachable = false;
        Assert.Equal("Success", await client.GetStringAsync("/probe/change-password"));
    }

    [Theory]
    [InlineData("en", "Your session ended")]
    [InlineData("es", "Su sesión terminó")]
    public async Task Ending_the_session_clears_it_and_explains_why_at_the_sign_in(string language, string notice)
    {
        await using var web = CreateHarness();
        var client = await web.SignedInAsync("admin@andina.example", language);

        var response = await client.GetAsync("/session-ended");
        var login = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);
        var protectedPage = await client.GetAsync("/account");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/login?error=session-ended", response.Headers.Location!.OriginalString);
        Assert.Contains(notice, login);
        Assert.StartsWith("/login", protectedPage.Headers.Location!.OriginalString);
    }

    private sealed class ProbeEndpoint : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseEndpoints(endpoints =>
            {
                endpoints.MapGet("/probe/change-password", async (string? current, ApiCompaniesClient api, CancellationToken token) =>
                    Describe(await api.ChangePasswordAsync(current ?? "correct", "New-Horse-1!", token)));
                endpoints.MapPost("/probe/other", async (ApiCompaniesClient api, CancellationToken token) =>
                    Describe(await api.ListCompaniesAsync(token)));
            });
        };

        private static string Describe(ApiResult result) => result.Status is ApiStatus.Rejected
            ? $"Rejected: {result.Problem}"
            : result.Status.ToString();
    }
}

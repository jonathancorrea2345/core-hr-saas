using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Web.Tests;

public class ChangePasswordTests
{
    private const string Pending = "new-admin@andina.example";
    private const string Regular = "admin@andina.example";

    // ---- An account that still has its initial password

    [Theory]
    [InlineData("/")]
    [InlineData("/account")]
    public async Task An_account_with_an_initial_password_is_taken_to_change_it_from_any_page(string path)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Pending);

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/change-password", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task That_account_can_still_open_the_change_page_sign_out_switch_language_and_load_assets()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Pending);

        var page = await client.GetAsync("/change-password");
        var asset = await client.GetAsync("/app.css");
        var language = await client.GetAsync("/culture?culture=es&redirectUri=%2Faccount");
        var signOut = await WebHarness.PostFormAsync(client, "/change-password", "/logout", []);

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal(HttpStatusCode.OK, asset.StatusCode);
        Assert.Equal("/account", language.Headers.Location!.OriginalString);
        Assert.Equal("/login", signOut.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task The_change_page_tells_the_account_why_it_is_there()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Pending);

        var page = await WebHarness.GetAsync(client, "/change-password");

        Assert.Contains("must change your password", page);
    }

    // ---- An account without that obligation

    [Fact]
    public async Task Other_accounts_open_their_pages_and_can_change_the_password_when_they_want()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Regular);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/account")).StatusCode);
        var page = await WebHarness.GetAsync(client, "/change-password");

        Assert.DoesNotContain("must change your password", page);
        Assert.Contains("name=\"currentPassword\"", page);
        Assert.Contains("name=\"newPassword\"", page);
        Assert.Contains("type=\"password\"", page);
    }

    [Fact]
    public async Task Without_a_session_the_change_page_asks_to_sign_in()
    {
        await using var web = new WebHarness();

        var response = await web.CreateClient().GetAsync("/change-password");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/login", response.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("en", "Change password")]
    [InlineData("es", "Cambiar contraseña")]
    public async Task The_change_page_is_shown_in_the_requested_language(string language, string title)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Regular, language);

        Assert.Contains(title, await WebHarness.GetAsync(client, "/change-password"));
    }

    // ---- Changing it

    [Fact]
    public async Task A_correct_change_replaces_the_password_and_frees_the_account_without_signing_in_again()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Pending);

        var response = await Change(client, "correct", FakeApiState.StrongPassword);
        var confirmation = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);
        var account = await client.GetAsync("/account");

        Assert.Equal("/change-password?changed=true", response.Headers.Location!.OriginalString);
        Assert.Contains("password was changed", confirmation);
        Assert.Equal(HttpStatusCode.OK, account.StatusCode);
        Assert.Equal(FakeApiState.StrongPassword, web.State.Accounts[Pending].Password);
        Assert.False(web.State.Accounts[Pending].MustChangePassword);
    }

    [Fact]
    public async Task The_session_goes_on_with_the_new_token_the_api_answered_and_its_expiry()
    {
        await using var web = new WebHarness(services =>
            services.AddTransient<Microsoft.AspNetCore.Hosting.IStartupFilter, SessionProbe>());
        var client = await web.SignedInAsync(Pending);
        var oldToken = await (await client.GetAsync("/change-password/probe-session")).Content.ReadAsStringAsync();

        await Change(client, "correct", FakeApiState.StrongPassword);
        var session = (await (await client.GetAsync("/change-password/probe-session")).Content.ReadAsStringAsync()).Split('|');

        // The token is the one in the answer, not the one the change was made with, and it works:
        // the API has already stopped accepting the old one.
        Assert.NotEqual(oldToken.Split('|')[0], session[0]);
        Assert.Equal(web.State.Accounts[Pending].CurrentToken, session[0]);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/company")).StatusCode);
        Assert.Equal(web.State.Accounts[Pending].CurrentToken, web.State.Calls.Last(call => call.Path == "/company").Bearer);
        // The cookie expires with the new token (the simulated API answers 30 minutes), not with the first one (1 hour).
        var remaining = DateTimeOffset.Parse(session[1], System.Globalization.CultureInfo.InvariantCulture) - DateTimeOffset.UtcNow;
        Assert.InRange(remaining.TotalSeconds, 1700, 1810);
    }

    [Fact]
    public async Task A_rejected_change_keeps_the_token_the_session_had()
    {
        await using var web = new WebHarness(services =>
            services.AddTransient<Microsoft.AspNetCore.Hosting.IStartupFilter, SessionProbe>());
        var client = await web.SignedInAsync(Pending);
        var before = await (await client.GetAsync("/change-password/probe-session")).Content.ReadAsStringAsync();

        await Change(client, "wrong", FakeApiState.StrongPassword);
        var after = await (await client.GetAsync("/change-password/probe-session")).Content.ReadAsStringAsync();

        Assert.Equal(before, after);
    }

    // Shows what the cookie of the session holds, so a test can see the token and expiry without reading the cookie.
    private sealed class SessionProbe : Microsoft.AspNetCore.Hosting.IStartupFilter
    {
        public Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> Configure(
            Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseEndpoints(endpoints => endpoints.MapGet("/change-password/probe-session", async (HttpContext context) =>
            {
                var result = await context.AuthenticateAsync();

                return $"{result.Properties!.GetTokenValue("access_token")}|{result.Properties!.ExpiresUtc:O}";
            }));
        };
    }

    [Theory]
    [InlineData("wrong", FakeApiState.StrongPassword)]
    [InlineData("correct", "short")]
    [InlineData("correct", "correct")]
    [InlineData("", FakeApiState.StrongPassword)]
    [InlineData("correct", "")]
    public async Task A_change_the_api_does_not_accept_changes_nothing_and_keeps_the_obligation(string current, string next)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Pending);

        var response = await Change(client, current, next);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/change-password?error=rejected", response.Headers.Location!.OriginalString);
        Assert.Contains("could not be changed", page);
        Assert.Equal(FakeApiState.Password, web.State.Accounts[Pending].Password);
        Assert.True(web.State.Accounts[Pending].MustChangePassword);
        Assert.Equal("/change-password", (await client.GetAsync("/account")).Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task A_session_the_api_rejects_ends_when_the_change_is_sent()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Regular);
        web.State.RejectedSessions.Add(Regular);

        var response = await Change(client, "correct", FakeApiState.StrongPassword);

        Assert.Equal("/session-ended", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task An_api_that_does_not_answer_is_reported_and_the_session_stays()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Regular);
        var form = await WebHarness.GetAsync(client, "/change-password");
        web.State.Unreachable = true;

        var response = await Change(client, "correct", FakeApiState.StrongPassword);
        web.State.Unreachable = false;

        Assert.Contains("name=\"currentPassword\"", form);
        Assert.Equal("/change-password?error=unavailable", response.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/account")).StatusCode);
    }

    [Fact]
    public async Task Changing_the_password_requires_a_session()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Regular);
        var anonymous = web.CreateClient();
        var page = await WebHarness.GetAsync(client, "/change-password");

        var response = await anonymous.PostAsync(
            "/change-password",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["currentPassword"] = "correct", ["newPassword"] = FakeApiState.StrongPassword }));

        Assert.NotEmpty(page);
        Assert.NotEqual(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(FakeApiState.Password, web.State.Accounts[Regular].Password);
    }

    private static Task<HttpResponseMessage> Change(HttpClient client, string current, string next) =>
        WebHarness.PostFormAsync(
            client,
            "/change-password",
            "/change-password",
            new() { ["currentPassword"] = current, ["newPassword"] = next });
}

using System.Net;

namespace CoreHr.Web.Tests;

public class AcceptInvitationPageTests
{
    private const string Email = "pending@andina.example";
    private const string Link = "/accept-invitation?email=pending%40andina.example&token=valid-invitation";

    [Fact]
    public async Task The_page_opens_without_a_session_and_asks_for_the_password()
    {
        await using var web = new WebHarness();

        var response = await web.CreateClient().GetAsync(Link);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($"name=\"email\" value=\"{Email}\"", page);
        Assert.Contains("name=\"token\" value=\"valid-invitation\"", page);
        Assert.Contains("name=\"newPassword\"", page);
        Assert.Contains("autocomplete=\"new-password\"", page);
    }

    [Fact]
    public async Task The_code_of_the_link_is_not_sent_on_to_other_sites()
    {
        await using var web = new WebHarness();

        var response = await web.CreateClient().GetAsync(Link);

        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
    }

    [Theory]
    [InlineData("/accept-invitation")]
    [InlineData("/accept-invitation?email=pending%40andina.example")]
    [InlineData("/accept-invitation?token=valid-invitation")]
    public async Task A_page_without_the_email_and_the_code_says_the_link_is_not_valid_and_has_no_form(string path)
    {
        await using var web = new WebHarness();

        var page = await WebHarness.GetAsync(web.CreateClient(), path);

        Assert.Contains("invalid or expired", page);
        Assert.DoesNotContain("name=\"newPassword\"", page);
    }

    [Fact]
    public async Task A_valid_link_and_password_activate_the_account_and_lead_to_signing_in()
    {
        await using var web = new WebHarness();
        var client = web.CreateClient();

        var response = await Accept(client, Email, "valid-invitation", FakeApiState.StrongPassword);
        var login = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/login?accepted=true", response.Headers.Location.OriginalString);
        Assert.Equal([(Email, FakeApiState.StrongPassword)], web.State.Accepted);
        Assert.Contains("Your account is active", login);
    }

    [Fact]
    public async Task A_false_used_or_expired_link_is_reported_without_a_form_and_without_details_in_the_address()
    {
        await using var web = new WebHarness();
        var client = web.CreateClient();

        var response = await Accept(client, Email, "made-up", FakeApiState.StrongPassword);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/accept-invitation?error=invalid-link", response.Headers.Location!.OriginalString);
        Assert.Contains("Ask your administrator for a new invitation", page);
        Assert.DoesNotContain("name=\"newPassword\"", page);
        Assert.Empty(web.State.Accepted);
    }

    [Fact]
    public async Task A_password_the_api_refuses_shows_the_reason_keeps_the_link_and_never_returns_what_was_typed()
    {
        await using var web = new WebHarness();
        var client = web.CreateClient();

        var response = await Accept(client, Email, "valid-invitation", "weak");
        var location = response.Headers.Location!.OriginalString;
        var page = await WebHarness.GetAsync(client, location);

        Assert.StartsWith("/accept-invitation?", location);
        Assert.Contains("error=rejected", location);
        Assert.DoesNotContain("weak", location);
        Assert.Contains("Passwords must be at least 8 characters.", page);
        Assert.Contains("name=\"token\" value=\"valid-invitation\"", page);
        Assert.DoesNotContain("value=\"weak\"", page);
        Assert.Empty(web.State.Accepted);
    }

    [Fact]
    public async Task With_the_api_down_the_form_stays_and_says_the_service_is_unavailable()
    {
        await using var web = new WebHarness();
        var client = web.CreateClient();
        await WebHarness.GetAsync(client, Link);
        web.State.Unreachable = true;

        var response = await Accept(client, Email, "valid-invitation", FakeApiState.StrongPassword);
        web.State.Unreachable = false;
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Contains("error=unavailable", response.Headers.Location!.OriginalString);
        Assert.Contains("service is unavailable", page);
        Assert.Contains("name=\"newPassword\"", page);
    }

    [Fact]
    public async Task A_missing_password_is_rejected_without_calling_the_api()
    {
        await using var web = new WebHarness();
        var client = web.CreateClient();
        var before = web.State.Calls.Count(call => call.Path == "/auth/accept-invitation");

        var response = await Accept(client, Email, "valid-invitation", "");

        Assert.Contains("error=rejected", response.Headers.Location!.OriginalString);
        Assert.Equal(before, web.State.Calls.Count(call => call.Path == "/auth/accept-invitation"));
    }

    [Fact]
    public async Task The_page_and_the_notice_speak_spanish_when_asked()
    {
        await using var web = new WebHarness();
        var client = web.CreateClient("es");

        var page = await WebHarness.GetAsync(client, Link);
        var login = await WebHarness.GetAsync(client, "/login?accepted=true");

        Assert.Contains("Elige tu contraseña", page);
        Assert.Contains("Tu cuenta está activa", login);
    }

    private static Task<HttpResponseMessage> Accept(HttpClient client, string email, string token, string password) =>
        WebHarness.PostFormAsync(
            client, Link, "/accept-invitation", new() { ["email"] = email, ["token"] = token, ["newPassword"] = password });
}

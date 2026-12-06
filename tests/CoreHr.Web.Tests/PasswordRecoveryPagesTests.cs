using System.Net;

namespace CoreHr.Web.Tests;

/// <summary>The pages that let someone without a session ask for a new password and define it.</summary>
public class PasswordRecoveryPagesTests
{
    private const string Email = "employee@andina.example";
    private const string ResetPage = "/reset-password?email=employee%40andina.example&token=valid-code";

    // ---- Open to anyone

    [Theory]
    [InlineData("/forgot-password")]
    [InlineData(ResetPage)]
    public async Task Both_pages_open_without_a_session(string path)
    {
        await using var web = new WebHarness();

        var response = await web.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_sign_in_page_links_to_asking_for_a_new_password_and_confirms_a_reset()
    {
        await using var web = new WebHarness();
        var client = web.CreateClient();

        var plain = await WebHarness.GetAsync(client, "/login");
        var afterReset = await WebHarness.GetAsync(client, "/login?reset=true");

        Assert.Contains("href=\"/forgot-password\"", plain);
        Assert.DoesNotContain("password was reset", plain);
        Assert.Contains("password was reset", afterReset);
    }

    // ---- Asking for the link

    [Theory]
    [InlineData(Email)]
    [InlineData("nobody@example.com")]
    public async Task The_same_notice_is_shown_whether_or_not_the_account_exists(string email)
    {
        await using var web = new WebHarness();
        var client = web.CreateClient();

        var response = await WebHarness.PostFormAsync(client, "/forgot-password", "/forgot-password", new() { ["email"] = $"  {email} " });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/forgot-password?sent=true", response.Headers.Location!.OriginalString);
        Assert.Contains("If the account exists, you will receive an email", page);
        Assert.Equal([email], web.State.RecoveryRequests);
    }

    [Fact]
    public async Task Without_having_asked_the_page_shows_no_notice()
    {
        await using var web = new WebHarness();

        var page = await WebHarness.GetAsync(web.CreateClient(), "/forgot-password");

        Assert.DoesNotContain("If the account exists", page);
    }

    [Theory]
    [InlineData("", "rejected")]
    [InlineData("not-an-email", "rejected")]
    public async Task A_missing_or_malformed_email_is_not_accepted(string email, string error)
    {
        await using var web = new WebHarness();

        var response = await WebHarness.PostFormAsync(web.CreateClient(), "/forgot-password", "/forgot-password", new() { ["email"] = email });

        Assert.Equal($"/forgot-password?error={error}", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task With_the_api_down_the_page_says_so_and_does_not_claim_a_mail_was_sent()
    {
        await using var web = new WebHarness();
        var client = web.CreateClient();
        web.State.Unreachable = true;

        var response = await WebHarness.PostFormAsync(client, "/forgot-password", "/forgot-password", new() { ["email"] = Email });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/forgot-password?error=unavailable", response.Headers.Location!.OriginalString);
        Assert.Contains("service is unavailable", page);
        Assert.DoesNotContain("If the account exists", page);
    }

    // ---- Defining the new password

    [Fact]
    public async Task The_form_carries_the_email_and_the_code_of_the_link_and_asks_for_the_new_password()
    {
        await using var web = new WebHarness();

        var page = await WebHarness.GetAsync(web.CreateClient(), ResetPage);

        Assert.Contains($"name=\"email\" value=\"{Email}\"", page);
        Assert.Contains("name=\"token\" value=\"valid-code\"", page);
        Assert.Contains("name=\"newPassword\"", page);
        Assert.Contains("autocomplete=\"new-password\"", page);
    }

    [Fact]
    public async Task The_code_of_the_link_is_not_sent_on_to_other_sites()
    {
        await using var web = new WebHarness();

        var response = await web.CreateClient().GetAsync(ResetPage);

        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
    }

    [Theory]
    [InlineData("/reset-password")]
    [InlineData("/reset-password?email=employee%40andina.example")]
    [InlineData("/reset-password?token=valid-code")]
    public async Task A_page_without_the_email_and_the_code_offers_asking_for_another_link_instead_of_a_form(string path)
    {
        await using var web = new WebHarness();

        var page = await WebHarness.GetAsync(web.CreateClient(), path);

        Assert.Contains("not valid or has expired", page);
        Assert.Contains("href=\"/forgot-password\"", page);
        Assert.DoesNotContain("name=\"newPassword\"", page);
    }

    [Fact]
    public async Task A_valid_link_and_password_change_it_and_lead_to_signing_in()
    {
        await using var web = new WebHarness();
        var client = web.CreateClient();

        var response = await Reset(client, Email, "valid-code", FakeApiState.StrongPassword);

        Assert.Equal("/login?reset=true", response.Headers.Location!.OriginalString);
        Assert.Equal([(Email, FakeApiState.StrongPassword)], web.State.Resets);
        Assert.Equal(FakeApiState.StrongPassword, web.State.Accounts[Email].Password);
    }

    [Fact]
    public async Task A_false_used_or_expired_link_is_reported_without_a_form_and_without_details_in_the_address()
    {
        await using var web = new WebHarness();
        var client = web.CreateClient();

        var response = await Reset(client, Email, "made-up", FakeApiState.StrongPassword);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/reset-password?error=invalid-link", response.Headers.Location!.OriginalString);
        Assert.Contains("not valid or has expired", page);
        Assert.Contains("href=\"/forgot-password\"", page);
        Assert.DoesNotContain("name=\"newPassword\"", page);
        Assert.Empty(web.State.Resets);
    }

    [Fact]
    public async Task A_password_the_api_refuses_shows_the_reason_keeps_the_link_and_never_returns_what_was_typed()
    {
        await using var web = new WebHarness();
        var client = web.CreateClient();

        var response = await Reset(client, Email, "valid-code", "weak");
        var location = response.Headers.Location!.OriginalString;
        var page = await WebHarness.GetAsync(client, location);

        Assert.StartsWith("/reset-password?", location);
        Assert.Contains("error=rejected", location);
        Assert.DoesNotContain("weak", location);
        Assert.Contains("Passwords must be at least 8 characters.", page);
        Assert.Contains("name=\"token\" value=\"valid-code\"", page);
        Assert.DoesNotContain("value=\"weak\"", page);
        Assert.Empty(web.State.Resets);
    }

    [Fact]
    public async Task With_the_api_down_the_form_stays_and_says_the_service_is_unavailable()
    {
        await using var web = new WebHarness();
        var client = web.CreateClient();
        var pageBefore = await WebHarness.GetAsync(client, ResetPage);
        web.State.Unreachable = true;

        var response = await Reset(client, Email, "valid-code", FakeApiState.StrongPassword);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Contains("error=unavailable", response.Headers.Location!.OriginalString);
        Assert.Contains("service is unavailable", page);
        Assert.Contains("name=\"newPassword\"", page);
        Assert.Contains("name=\"newPassword\"", pageBefore);
    }

    // ---- Both languages

    [Fact]
    public async Task The_pages_speak_spanish_when_asked()
    {
        await using var web = new WebHarness();
        var client = web.CreateClient("es");

        var forgot = await WebHarness.GetAsync(client, "/forgot-password");
        var reset = await WebHarness.GetAsync(client, ResetPage);

        Assert.Contains("contraseña", forgot);
        Assert.DoesNotContain("Forgot your password", forgot);
        Assert.Contains("contraseña", reset);
        Assert.DoesNotContain("Choose a new password", reset);
    }

    private static Task<HttpResponseMessage> Reset(HttpClient client, string email, string code, string password) =>
        WebHarness.PostFormAsync(
            client,
            $"/reset-password?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(code)}",
            "/reset-password",
            new() { ["email"] = email, ["token"] = code, ["newPassword"] = password });
}

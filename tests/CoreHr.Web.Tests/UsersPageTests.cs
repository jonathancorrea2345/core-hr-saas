using System.Net;

namespace CoreHr.Web.Tests;

public class UsersPageTests
{
    private const string Admin = "admin@andina.example";

    // ---- The list

    [Fact]
    public async Task The_company_admin_sees_the_accounts_with_email_role_and_status()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);

        var page = await WebHarness.GetAsync(client, "/users");

        Assert.Contains("maria@andina.example", page);
        Assert.Contains("<td>HR</td>", page);
        Assert.Contains("pending@andina.example", page);
        Assert.Contains("Pending", page);
        Assert.Contains("Active", page);
    }

    [Fact]
    public async Task The_list_is_shown_in_the_requested_language()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin, "es");

        var page = await WebHarness.GetAsync(client, "/users");

        Assert.Contains("Usuarios", page);
        Assert.Contains("Pendiente", page);
        Assert.Contains("Activa", page);
        Assert.Contains("Invitar", page);
        Assert.Contains("Reenviar", page);
    }

    [Fact]
    public async Task Only_a_pending_account_offers_the_resend()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        var pending = web.State.Users.Single(user => user.Status == "Pending");
        var active = web.State.Users.First(user => user.Status == "Active");

        var page = await WebHarness.GetAsync(client, "/users");

        Assert.Contains($"action=\"/users/{pending.Id}/resend\"", page);
        Assert.DoesNotContain($"action=\"/users/{active.Id}/resend\"", page);
    }

    [Fact]
    public async Task An_email_is_shown_as_text_never_as_markup()
    {
        await using var web = new WebHarness();
        web.State.Users.Add(new("<script>alert(1)</script>@x.example", "Employee", "Pending"));
        var client = await web.SignedInAsync(Admin);

        var raw = (await WebHarness.GetFollowingAsync(client, "/users")).Body;

        Assert.DoesNotContain("<script>alert(1)</script>", raw);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", raw);
    }

    // ---- Inviting

    [Fact]
    public async Task Inviting_a_person_confirms_it_and_lists_the_account_as_pending()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);

        var response = await WebHarness.PostFormAsync(
            client, "/users", "/users/invite", new() { ["email"] = " new@andina.example ", ["role"] = "Manager" });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/users?invited=true", response.Headers.Location.OriginalString);
        Assert.Contains("The invitation was sent.", page);
        Assert.Contains(web.State.Users, user => user.Email == "new@andina.example" && user.Role == "Manager" && user.Status == "Pending");
        Assert.Contains("new@andina.example", page);
    }

    [Fact]
    public async Task A_rejected_invitation_shows_the_reason_and_keeps_what_was_typed()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);

        var response = await WebHarness.PostFormAsync(
            client, "/users", "/users/invite", new() { ["email"] = "maria@andina.example", ["role"] = "Hr" });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.StartsWith("/users?error=rejected", response.Headers.Location.OriginalString);
        Assert.Contains("could not be sent. Check the email and the role", page);
        Assert.Contains("value=\"maria@andina.example\"", page);
        Assert.Single(web.State.Users, user => user.Email == "maria@andina.example");
    }

    [Fact]
    public async Task An_empty_email_is_rejected_without_calling_the_api()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        var before = web.State.Calls.Count(call => call.Path == "/users/invitations");

        var response = await WebHarness.PostFormAsync(client, "/users", "/users/invite", new() { ["email"] = "  ", ["role"] = "Hr" });

        Assert.StartsWith("/users?error=rejected", response.Headers.Location!.OriginalString);
        Assert.Equal(before, web.State.Calls.Count(call => call.Path == "/users/invitations"));
    }

    [Fact]
    public async Task When_the_mail_fails_the_admin_is_told_the_account_is_pending_and_can_resend()
    {
        await using var web = new WebHarness();
        web.State.MailFails = true;
        var client = await web.SignedInAsync(Admin);

        var response = await WebHarness.PostFormAsync(
            client, "/users", "/users/invite", new() { ["email"] = "late@andina.example", ["role"] = "Hr" });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/users?error=mail-failed", response.Headers.Location.OriginalString);
        Assert.Contains("could not be sent", page);
        Assert.Contains("late@andina.example", page);
    }

    [Fact]
    public async Task An_unreachable_api_is_reported_as_unavailable_when_inviting()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        await WebHarness.GetAsync(client, "/users");
        web.State.Unreachable = true;

        var response = await WebHarness.PostFormAsync(client, "/change-password", "/users/invite", new() { ["email"] = "x@andina.example", ["role"] = "Hr" });
        web.State.Unreachable = false;

        Assert.StartsWith("/users?error=unavailable", response.Headers.Location!.OriginalString);
    }

    // ---- Resending

    [Fact]
    public async Task Resending_confirms_it_and_the_api_receives_the_account()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        var pending = web.State.Users.Single(user => user.Status == "Pending");

        var response = await WebHarness.PostFormAsync(client, "/users", $"/users/{pending.Id}/resend", []);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/users?resent=true", response.Headers.Location.OriginalString);
        Assert.Contains("The invitation was sent again.", page);
        Assert.Equal([pending.Id], web.State.Resends);
    }

    [Fact]
    public async Task Resending_to_an_active_account_or_a_missing_one_is_reported()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        var active = web.State.Users.First(user => user.Status == "Active");

        var already = await WebHarness.PostFormAsync(client, "/users", $"/users/{active.Id}/resend", []);
        var missing = await WebHarness.PostFormAsync(client, "/users", $"/users/{Guid.NewGuid()}/resend", []);

        Assert.Equal("/users?error=already-active", already.Headers.Location!.OriginalString);
        Assert.Contains("already has a password", await WebHarness.GetAsync(client, already.Headers.Location.OriginalString));
        Assert.Equal("/users?error=not-found", missing.Headers.Location!.OriginalString);
        Assert.Empty(web.State.Resends);
    }

    [Fact]
    public async Task When_the_mail_fails_on_resend_the_admin_is_told()
    {
        await using var web = new WebHarness();
        web.State.MailFails = true;
        var client = await web.SignedInAsync(Admin);
        var pending = web.State.Users.Single(user => user.Status == "Pending");

        var response = await WebHarness.PostFormAsync(client, "/users", $"/users/{pending.Id}/resend", []);

        Assert.Equal("/users?error=mail-failed", response.Headers.Location!.OriginalString);
    }

    // ---- Who can use it, and the API failing

    [Theory]
    [InlineData("platform@corehr.example")]
    [InlineData("employee@andina.example")]
    public async Task Other_roles_cannot_open_the_page_invite_or_resend(string email)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);
        var pending = web.State.Users.Single(user => user.Status == "Pending");
        var before = web.State.Users.Count;

        var list = await client.GetAsync("/users");
        var invite = await client.PostAsync("/users/invite", new FormUrlEncodedContent(new Dictionary<string, string> { ["email"] = "x@andina.example", ["role"] = "Hr" }));
        var resend = await client.PostAsync($"/users/{pending.Id}/resend", new FormUrlEncodedContent([]));

        Assert.Equal("/not-found", list.Headers.Location!.OriginalString);
        Assert.Equal("/not-found", invite.Headers.Location!.OriginalString);
        Assert.Equal("/not-found", resend.Headers.Location!.OriginalString);
        Assert.Equal(before, web.State.Users.Count);
        Assert.Empty(web.State.Resends);
    }

    [Fact]
    public async Task Someone_without_a_session_is_sent_to_sign_in()
    {
        await using var web = new WebHarness();

        var response = await web.CreateClient().GetAsync("/users");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/login", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task A_rejected_session_ends_it()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        web.State.RejectedSessions.Add(Admin);

        var page = await client.GetAsync("/users");

        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Contains("session-ended", page.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task An_unreachable_api_shows_the_page_as_unavailable()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        web.State.Unreachable = true;

        var body = WebUtility.HtmlDecode(await (await client.GetAsync("/users")).Content.ReadAsStringAsync());
        web.State.Unreachable = false;

        Assert.Contains("service is unavailable", body);
    }

    [Fact]
    public async Task An_account_that_must_change_its_password_is_sent_to_do_it()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync("new-admin@andina.example");

        var response = await client.GetAsync("/users");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("change-password", response.Headers.Location!.OriginalString);
    }
}

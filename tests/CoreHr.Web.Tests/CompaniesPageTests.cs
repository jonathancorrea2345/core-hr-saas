using System.Net;

namespace CoreHr.Web.Tests;

public class CompaniesPageTests
{
    private const string Platform = "platform@corehr.example";

    // ---- The list

    [Fact]
    public async Task The_platform_admin_sees_every_company_with_its_identifier_name_and_status()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);

        var page = await WebHarness.GetAsync(client, "/companies");

        Assert.Contains("andina-foods", page);
        Assert.Contains("Andina Foods", page);
        Assert.Contains("harbor-analytics", page);
        Assert.Contains("Harbor Analytics", page);
        Assert.Contains("Active", page);
        Assert.Contains("Suspended", page);
    }

    [Theory]
    [InlineData("en", "Companies", "Active", "Suspended", "Suspend", "Reactivate")]
    [InlineData("es", "Empresas", "Activa", "Suspendida", "Suspender", "Reactivar")]
    public async Task The_list_is_shown_in_the_requested_language(
        string language, string title, string active, string suspended, string suspend, string reactivate)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform, language);

        var page = await WebHarness.GetAsync(client, "/companies");

        Assert.Contains(title, page);
        Assert.Contains(active, page);
        Assert.Contains(suspended, page);
        Assert.Contains(suspend, page);
        Assert.Contains(reactivate, page);
    }

    [Fact]
    public async Task Each_company_offers_only_the_change_that_applies_to_it()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);
        var active = web.State.Companies[0];
        var suspended = web.State.Companies[1];

        var page = await WebHarness.GetAsync(client, "/companies");

        Assert.Contains($"action=\"/companies/{active.Id}/suspend\"", page);
        Assert.DoesNotContain($"action=\"/companies/{active.Id}/reactivate\"", page);
        Assert.Contains($"action=\"/companies/{suspended.Id}/reactivate\"", page);
        Assert.DoesNotContain($"action=\"/companies/{suspended.Id}/suspend\"", page);
    }

    [Fact]
    public async Task A_name_is_shown_as_text_never_as_markup()
    {
        await using var web = new WebHarness();
        web.State.Companies.Add(new("evil", "<script>alert(1)</script>", "Active"));
        var client = await web.SignedInAsync(Platform);

        var raw = (await WebHarness.GetFollowingAsync(client, "/companies")).Body;

        Assert.DoesNotContain("<script>alert(1)</script>", raw);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", raw);
    }

    // ---- Suspending and reactivating

    [Fact]
    public async Task Suspending_a_company_shows_it_as_suspended()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);
        var company = web.State.Companies[0];

        var response = await WebHarness.PostFormAsync(client, "/companies", $"/companies/{company.Id}/suspend", []);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/companies?changed=true", response.Headers.Location!.OriginalString);
        Assert.Equal("Suspended", company.Status);
        Assert.Contains("status was changed", page);
    }

    [Fact]
    public async Task Reactivating_a_company_shows_it_as_active()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);
        var company = web.State.Companies[1];

        var response = await WebHarness.PostFormAsync(client, "/companies", $"/companies/{company.Id}/reactivate", []);

        Assert.Equal("/companies?changed=true", response.Headers.Location!.OriginalString);
        Assert.Equal("Active", company.Status);
    }

    [Fact]
    public async Task A_company_that_no_longer_exists_is_reported()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);

        var response = await WebHarness.PostFormAsync(client, "/companies", $"/companies/{Guid.NewGuid()}/suspend", []);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/companies?error=not-found", response.Headers.Location!.OriginalString);
        Assert.Contains("does not exist", page);
    }

    [Fact]
    public async Task A_change_needs_the_antiforgery_token()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);
        var company = web.State.Companies[0];

        var response = await client.PostAsync($"/companies/{company.Id}/suspend", new FormUrlEncodedContent([]));

        Assert.NotEqual(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("Active", company.Status);
    }

    // ---- When the API or the session fail

    [Fact]
    public async Task A_session_the_api_rejects_ends_when_the_list_is_opened()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);
        web.State.RejectedSessions.Add(Platform);

        var response = await client.GetAsync("/companies");

        // A page redirects with the address of its own host; only the path matters.
        var location = response.Headers.Location!;
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/session-ended", location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString);
    }

    [Fact]
    public async Task A_session_the_api_rejects_ends_when_a_change_is_sent()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);
        var company = web.State.Companies[0];
        var form = await WebHarness.GetAsync(client, "/companies");
        web.State.RejectedSessions.Add(Platform);

        var response = await WebHarness.PostFormAsync(client, "/change-password", $"/companies/{company.Id}/suspend", []);

        Assert.Contains("/suspend", form);
        Assert.Equal("/session-ended", response.Headers.Location!.OriginalString);
        Assert.Equal("Active", company.Status);
    }

    [Fact]
    public async Task An_error_page_that_is_not_json_is_a_refusal_not_a_crash()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);
        web.State.HtmlErrors = true;

        var response = await client.GetAsync("/companies");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.Equal("/not-found", location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString);
    }

[Theory]    [InlineData(HttpStatusCode.OK)]    [InlineData(HttpStatusCode.BadGateway)]    public async Task A_page_that_is_not_json_where_data_was_expected_is_reported_as_unavailable(HttpStatusCode status)    {        await using var web = new WebHarness();        var client = await web.SignedInAsync(Platform);        web.State.HtmlErrors = true;        web.State.HtmlErrorStatus = status;        var page = await client.GetAsync("/companies");        var body = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());        Assert.Equal(HttpStatusCode.OK, page.StatusCode);        Assert.Contains("service is unavailable", body);    }
    [Fact]
    public async Task An_api_that_does_not_answer_is_reported_and_the_session_stays()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);
        web.State.Unreachable = true;

        var page = await client.GetAsync("/companies");
        var body = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
        web.State.Unreachable = false;

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("service is unavailable", body);
        Assert.Contains("Andina Foods", await WebHarness.GetAsync(client, "/companies"));
    }

    [Fact]
    public async Task A_change_while_the_api_does_not_answer_is_reported()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);
        var company = web.State.Companies[0];
        var form = await WebHarness.GetAsync(client, "/companies");
        web.State.Unreachable = true;

        var response = await WebHarness.PostFormAsync(client, "/change-password", $"/companies/{company.Id}/suspend", []);
        web.State.Unreachable = false;

        Assert.Contains("/suspend", form);
        Assert.Equal("/companies?error=unavailable", response.Headers.Location!.OriginalString);
    }

    // ---- Who can use it

    [Theory]
    [InlineData("admin@andina.example")]
    [InlineData("employee@andina.example")]
    public async Task Other_roles_cannot_open_the_list_or_change_a_company(string email)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);
        var company = web.State.Companies[0];
        var token = (await WebHarness.GetFollowingAsync(client, "/change-password")).Body;

        var list = await client.GetAsync("/companies");
        var change = await client.PostAsync($"/companies/{company.Id}/suspend", new FormUrlEncodedContent([]));

        Assert.Equal("/not-found", list.Headers.Location!.OriginalString);
        Assert.Equal("/not-found", change.Headers.Location!.OriginalString);
        Assert.Equal("Active", company.Status);
        Assert.NotEmpty(token);
    }

    [Fact]
    public async Task Without_a_session_the_list_asks_to_sign_in()
    {
        await using var web = new WebHarness();

        var response = await web.CreateClient().GetAsync("/companies");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/login", response.Headers.Location!.OriginalString);
    }
}

using System.Net;

namespace CoreHr.Web.Tests;

public class CompanyConfigurationPageTests
{
    private const string CompanyAdmin = "admin@andina.example";
    private const string Path = "/company";

    private static Dictionary<string, string> ValidForm() => new()
    {
        ["_handler"] = "company-configuration",
        ["Model.Name"] = "Andina Foods Group",
        ["Model.TimeZone"] = "Pacific Standard Time",
        ["Model.DefaultLanguage"] = "en",
    };

    // The zone the form offers must exist on the host running the tests.
    private static string AnyOtherZone() =>
        TimeZoneInfo.GetSystemTimeZones().Select(zone => zone.Id).First(id => id != "UTC");

    private static Dictionary<string, string> FormWithAnotherZone()
    {
        var form = ValidForm();
        form["Model.TimeZone"] = AnyOtherZone();

        return form;
    }

    // ---- Seeing the configuration

    [Fact]
    public async Task The_company_admin_sees_the_current_configuration()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(CompanyAdmin);

        var page = await WebHarness.GetAsync(client, Path);

        Assert.Contains("andina-foods", page);
        Assert.Contains("value=\"Andina Foods\"", page);
        Assert.Matches("<option[^>]*value=\"UTC\"[^>]*selected|<option[^>]*selected[^>]*value=\"UTC\"", page);
        Assert.Matches("<option[^>]*value=\"es\"[^>]*selected|<option[^>]*selected[^>]*value=\"es\"", page);
    }

    [Fact]
    public async Task The_identifier_is_shown_but_cannot_be_edited()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(CompanyAdmin);

        var page = await WebHarness.GetAsync(client, Path);

        Assert.Contains("andina-foods", page);
        Assert.DoesNotContain("Model.Identifier", page);
    }

    [Fact]
    public async Task A_stored_time_zone_the_host_does_not_list_is_still_offered()
    {
        await using var web = new WebHarness();
        web.State.Configuration.TimeZone = "Zone/Only-In-Storage";
        var client = await web.SignedInAsync(CompanyAdmin);

        var page = await WebHarness.GetAsync(client, Path);

        Assert.Contains("value=\"Zone/Only-In-Storage\"", page);
    }

    [Theory]
    [InlineData("en", "Company settings", "Identifier", "Save")]
    [InlineData("es", "Configuración de la empresa", "Identificador", "Guardar")]
    public async Task The_page_is_shown_in_the_requested_language(string language, string title, string identifier, string save)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(CompanyAdmin, language);

        var page = await WebHarness.GetAsync(client, Path);

        Assert.Contains(title, page);
        Assert.Contains(identifier, page);
        Assert.Contains(save, page);
    }

    // ---- Saving

    [Fact]
    public async Task Valid_values_are_saved_and_shown()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(CompanyAdmin);
        var form = FormWithAnotherZone();

        var response = await WebHarness.PostFormAsync(client, Path, Path, form);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/company?saved=true", ToLocal(response));
        Assert.Equal("Andina Foods Group", web.State.Configuration.Name);
        Assert.Equal(form["Model.TimeZone"], web.State.Configuration.TimeZone);
        Assert.Equal("en", web.State.Configuration.DefaultLanguage);
        Assert.Contains("value=\"Andina Foods Group\"", page);
        Assert.Contains("were saved", page);
    }

    [Fact]
    public async Task The_identifier_cannot_be_changed_by_posting_it()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(CompanyAdmin);
        var form = FormWithAnotherZone();
        form["Model.Identifier"] = "hijacked";
        form["Identifier"] = "hijacked";

        await WebHarness.PostFormAsync(client, Path, Path, form);

        Assert.Equal("andina-foods", web.State.Configuration.Identifier);
    }

    [Fact]
    public async Task An_empty_name_shows_the_reason_keeps_the_rest_and_changes_nothing()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(CompanyAdmin);
        var form = FormWithAnotherZone();
        form["Model.Name"] = "";

        var response = await WebHarness.PostFormAsync(client, Path, Path, form);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("The name is required.", page);
        Assert.Contains($"value=\"{form["Model.TimeZone"]}\"", page);
        Assert.Equal("Andina Foods", web.State.Configuration.Name);
        Assert.Equal("UTC", web.State.Configuration.TimeZone);
        Assert.Equal("es", web.State.Configuration.DefaultLanguage);
    }

    [Fact]
    public async Task A_value_is_shown_as_text_never_as_markup()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(CompanyAdmin);
        var form = FormWithAnotherZone();
        form["Model.Name"] = "\"><script>alert(1)</script>";

        await WebHarness.PostFormAsync(client, Path, Path, form);
        var raw = (await WebHarness.GetFollowingAsync(client, Path)).Body;

        Assert.DoesNotContain("<script>alert(1)</script>", raw);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", raw);
    }

    [Fact]
    public async Task A_post_without_the_antiforgery_token_changes_nothing()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(CompanyAdmin);

        var response = await client.PostAsync(Path, new FormUrlEncodedContent(ValidForm()));

        Assert.NotEqual(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("Andina Foods", web.State.Configuration.Name);
    }

    // ---- When the API or the session fail

    [Fact]
    public async Task A_session_the_api_rejects_ends_when_the_page_is_opened()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(CompanyAdmin);
        web.State.RejectedSessions.Add(CompanyAdmin);

        var response = await client.GetAsync(Path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/session-ended", ToLocal(response, pathOnly: true));
    }

    [Fact]
    public async Task A_session_the_api_rejects_ends_when_the_form_is_sent()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(CompanyAdmin);
        var form = FormWithAnotherZone();
        var token = await WebHarness.GetAsync(client, "/change-password");
        web.State.RejectedSessions.Add(CompanyAdmin);

        var response = await WebHarness.PostFormAsync(client, "/change-password", Path, form);

        Assert.Contains("currentPassword", token);
        Assert.Equal("/session-ended", ToLocal(response, pathOnly: true));
        Assert.Equal("Andina Foods", web.State.Configuration.Name);
    }

    [Fact]
    public async Task An_answer_with_no_body_is_reported_as_unavailable_not_as_a_crash()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(CompanyAdmin);
        web.State.EmptyBodies = true;

        var response = await client.GetAsync(Path);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("service is unavailable", page);
    }

    [Fact]
    public async Task An_api_that_does_not_answer_is_reported_when_the_page_is_opened()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(CompanyAdmin);
        web.State.Unreachable = true;

        var response = await client.GetAsync(Path);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("service is unavailable", page);
        Assert.DoesNotContain("<form", page);
    }

    [Fact]
    public async Task An_api_that_does_not_answer_is_reported_when_saving_and_keeps_what_was_typed()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(CompanyAdmin);
        var form = FormWithAnotherZone();
        var opened = await WebHarness.GetAsync(client, Path);
        web.State.Unreachable = true;

        var response = await WebHarness.PostFormAsync(client, "/change-password", Path, form);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Contains("Model.Name", opened);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("service is unavailable", page);
        Assert.Contains("value=\"Andina Foods Group\"", page);
        Assert.Equal("Andina Foods", web.State.Configuration.Name);
    }

    // ---- Who can use it

    [Theory]
    [InlineData("platform@corehr.example")]
    [InlineData("employee@andina.example")]
    public async Task Other_roles_cannot_open_the_page_or_save(string email)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);

        var page = await client.GetAsync(Path);
        var post = await client.PostAsync(Path, new FormUrlEncodedContent(ValidForm()));

        Assert.Equal("/not-found", ToLocal(page, pathOnly: true));
        Assert.Equal("/not-found", ToLocal(post, pathOnly: true));
        Assert.Equal("Andina Foods", web.State.Configuration.Name);
    }

    [Fact]
    public async Task Without_a_session_the_page_asks_to_sign_in()
    {
        await using var web = new WebHarness();

        var response = await web.CreateClient().GetAsync(Path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/login", ToLocal(response));
    }

    // A page redirects with the address of its own host; only the path (and query) matter.
    private static string ToLocal(HttpResponseMessage response, bool pathOnly = false)
    {
        var location = response.Headers.Location!;
        if (!location.IsAbsoluteUri)
        {
            return location.OriginalString;
        }

        return pathOnly ? location.AbsolutePath : location.PathAndQuery;
    }
}

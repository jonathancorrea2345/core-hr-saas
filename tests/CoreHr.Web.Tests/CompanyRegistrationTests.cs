using System.Net;

namespace CoreHr.Web.Tests;

public class CompanyRegistrationTests
{
    private const string Platform = "platform@corehr.example";
    private const string Path = "/companies/new";
    private const string Secret = "Initial-Secret-9!";

    private static Dictionary<string, string> ValidForm() => new()
    {
        ["_handler"] = "register-company",
        ["Model.Identifier"] = "river-labs",
        ["Model.Name"] = "River Labs",
        ["Model.TimeZone"] = "UTC",
        ["Model.DefaultLanguage"] = "en",
        ["Model.AdminEmail"] = "owner@river.example",
        ["Model.AdminPassword"] = Secret,
    };

    // ---- The form

    [Fact]
    public async Task The_form_asks_for_the_six_fields_and_never_shows_the_password()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);

        var page = await WebHarness.GetAsync(client, Path);

        foreach (var field in new[] { "Identifier", "Name", "TimeZone", "DefaultLanguage", "AdminEmail", "AdminPassword" })
        {
            Assert.Contains($"name=\"Model.{field}\"", page);
        }

        Assert.Matches("<input[^>]*name=\"Model.AdminPassword\"[^>]*type=\"password\"|<input[^>]*type=\"password\"[^>]*name=\"Model.AdminPassword\"", page);
    }

    [Fact]
    public async Task The_form_starts_on_utc_and_on_a_language_marked_as_selected()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform, "en");

        var page = await WebHarness.GetAsync(client, Path);

        // A browser ignores a value on the select itself: the option has to carry selected.
        Assert.Matches("<option[^>]*value=\"UTC\"[^>]*selected", page);
        Assert.Matches("<option[^>]*value=\"en\"[^>]*selected", page);
    }

    [Fact]
    public async Task The_time_zones_offered_are_the_ones_the_host_knows()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);

        var page = await WebHarness.GetAsync(client, Path);

        foreach (var zone in TimeZoneInfo.GetSystemTimeZones().Take(5))
        {
            Assert.Contains($"value=\"{zone.Id}\"", page);
        }

        Assert.Contains("value=\"es\"", page);
        Assert.Contains("value=\"en\"", page);
    }

    [Theory]
    [InlineData("en", "Register company", "Time zone", "Cancel")]
    [InlineData("es", "Registrar empresa", "Zona horaria", "Cancelar")]
    public async Task The_form_is_shown_in_the_requested_language(string language, string title, string zone, string cancel)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform, language);

        var page = await WebHarness.GetAsync(client, Path);

        Assert.Contains(title, page);
        Assert.Contains(zone, page);
        Assert.Contains(cancel, page);
    }

    [Fact]
    public async Task The_list_links_to_the_form()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);

        var page = await WebHarness.GetAsync(client, "/companies");

        Assert.Contains("href=\"/companies/new\"", page);
    }

    // ---- Registering

    [Fact]
    public async Task A_valid_company_is_registered_and_listed_as_active()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);

        var response = await WebHarness.PostFormAsync(client, Path, Path, ValidForm());
        var list = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/companies?registered=true", ToLocal(response));
        Assert.Contains("river-labs", list);
        Assert.Contains("River Labs", list);
        Assert.Contains("was registered", list);
        Assert.Equal("Active", web.State.Companies.Single(c => c.Identifier == "river-labs").Status);
    }

    [Fact]
    public async Task The_administrator_of_a_new_company_must_change_the_password_at_first_sign_in()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);

        await WebHarness.PostFormAsync(client, Path, Path, ValidForm());

        Assert.True(web.State.Accounts["owner@river.example"].MustChangePassword);
    }

    // ---- Rejections keep what was typed, except the password

    [Theory]
    [InlineData("Model.Identifier", "andina-foods", "A company with this identifier already exists.")]
    [InlineData("Model.AdminEmail", "admin@andina.example", "An account with this email already exists.")]
    [InlineData("Model.Name", "", "The identifier and the name are required.")]
    [InlineData("Model.AdminPassword", "short", "The initial password is not valid.")]
    [InlineData("Model.AdminEmail", "not-an-email", "The administrator email is not valid.")]
    public async Task A_rejected_registration_shows_the_reason_keeps_the_values_and_creates_nothing(
        string field, string value, string reason)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);
        var form = ValidForm();
        form[field] = value;
        var companies = web.State.Companies.Count;
        var accounts = web.State.Accounts.Count;

        var response = await WebHarness.PostFormAsync(client, Path, Path, form);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(reason, page);
        foreach (var (name, typed) in form.Where(f => f.Key.StartsWith("Model.", StringComparison.Ordinal)
                                                       && f.Key != "Model.AdminPassword" && f.Value.Length > 0))
        {
            Assert.Contains($"name=\"{name}\"", page);
            Assert.Contains($"value=\"{typed}\"", page);
        }

        Assert.Equal(companies, web.State.Companies.Count);
        Assert.Equal(accounts, web.State.Accounts.Count);
    }

    [Fact]
    public async Task The_password_is_never_sent_back_to_the_browser()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);
        var form = ValidForm();
        form["Model.Identifier"] = "andina-foods";

        var response = await WebHarness.PostFormAsync(client, Path, Path, form);
        var raw = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain(Secret, WebUtility.HtmlDecode(raw));
        Assert.Matches("name=\"Model.AdminPassword\"", raw);
    }

    [Fact]
    public async Task What_was_typed_is_shown_as_text_never_as_markup()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);
        var form = ValidForm();
        form["Model.Identifier"] = "andina-foods";
        form["Model.Name"] = "\"><script>alert(1)</script>";

        var response = await WebHarness.PostFormAsync(client, Path, Path, form);
        var raw = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain("<script>alert(1)</script>", raw);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", raw);
    }

    [Fact]
    public async Task A_post_without_the_antiforgery_token_creates_nothing()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);

        var response = await client.PostAsync(Path, new FormUrlEncodedContent(ValidForm()));

        Assert.NotEqual(HttpStatusCode.Redirect, response.StatusCode);
        Assert.DoesNotContain(web.State.Companies, c => c.Identifier == "river-labs");
    }

    // ---- When the API or the session fail

    [Fact]
    public async Task A_session_the_api_rejects_ends_when_the_form_is_sent()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);
        var form = ValidForm();
        var page = await WebHarness.GetAsync(client, Path);
        web.State.RejectedSessions.Add(Platform);

        var response = await WebHarness.PostFormAsync(client, "/change-password", Path, form);

        Assert.Contains("Model.Identifier", page);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/session-ended", ToLocal(response));
        Assert.DoesNotContain(web.State.Companies, c => c.Identifier == "river-labs");
    }

    [Fact]
    public async Task An_api_that_does_not_answer_is_reported_and_keeps_what_was_typed()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);
        var form = ValidForm();
        var token = await WebHarness.GetAsync(client, Path);
        web.State.Unreachable = true;

        var response = await WebHarness.PostFormAsync(client, "/change-password", Path, form);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Contains("Model.Identifier", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("service is unavailable", page);
        Assert.Contains("value=\"river-labs\"", page);
        Assert.DoesNotContain(Secret, page);
    }

    // ---- Who can use it

    [Theory]
    [InlineData("admin@andina.example")]
    [InlineData("employee@andina.example")]
    public async Task Other_roles_cannot_open_the_form_or_register(string email)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);

        var page = await client.GetAsync(Path);
        var post = await client.PostAsync(Path, new FormUrlEncodedContent(ValidForm()));

        Assert.Equal("/not-found", ToLocal(page));
        Assert.Equal("/not-found", ToLocal(post));
        Assert.DoesNotContain(web.State.Companies, c => c.Identifier == "river-labs");
    }

    [Fact]
    public async Task Without_a_session_the_form_asks_to_sign_in()
    {
        await using var web = new WebHarness();

        var response = await web.CreateClient().GetAsync(Path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/login", ToLocal(response));
    }

    // A page redirects with the address of its own host; only the path and query matter.
    private static string ToLocal(HttpResponseMessage response)
    {
        var location = response.Headers.Location!;

        return location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
    }
}

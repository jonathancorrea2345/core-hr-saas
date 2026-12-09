using System.Net;
using CoreHr.Contracts.Employees;

namespace CoreHr.Web.Tests;

public class OwnProfilePageTests
{
    private const string Employee = "employee@andina.example";

    private static EmployeeResponse Ana(DateOnly? left = null) => new(
        Guid.NewGuid(), "Ana", "Gómez", Guid.NewGuid(), "DOC-77", "ana.gomez@andina.example", new DateOnly(2026, 3, 1), Guid.NewGuid(),
        Guid.NewGuid(), "300 111 2222", "ana.home@example.com", "Calle 1", 4, "boss@andina.example", "Dora Boss", new DateOnly(2026, 12, 7), left);

    private static Dictionary<string, string> Typed(EmployeeResponse own) => new()
    {
        ["_handler"] = "contact",
        ["Model.Phone"] = "300 999 0000",
        ["Model.PersonalEmail"] = "ana.new@example.com",
        ["Model.Address"] = "Calle 2",
        ["Model.Version"] = own.Version.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    [Theory]
    [InlineData("en", "My profile", "Document number", "Contact data")]
    [InlineData("es", "Mi perfil", "Número de documento", "Datos de contacto")]
    public async Task The_employee_sees_their_record_and_can_change_only_the_contact(string language, string title, string document, string contact)
    {
        await using var web = new WebHarness();
        web.State.Own = Ana();
        var client = await web.SignedInAsync(Employee, language);

        var page = await WebHarness.GetAsync(client, "/me");

        Assert.Contains(title, page);
        Assert.Contains(document, page);
        Assert.Contains(contact, page);
        Assert.Contains("Ana Gómez", page);
        Assert.Contains("DOC-77", page);
        Assert.Contains("ana.gomez@andina.example", page);
        Assert.Contains("2026-03-01", page);
        Assert.Contains("Dora Boss", page);
        Assert.Contains("value=\"300 111 2222\"", page);
        Assert.Contains("value=\"ana.home@example.com\"", page);
        Assert.Contains("value=\"Calle 1\"", page);
        Assert.Contains("name=\"Model.Version\" value=\"4\"", page);
        foreach (var name in new[] { "Model.Phone", "Model.PersonalEmail", "Model.Address" })
        {
            Assert.Contains($"name=\"{name}\"", page);
        }

        foreach (var name in new[] { "FirstName", "LastName", "WorkEmail", "DocumentNumber", "HireDate", "PositionId", "DepartmentId", "ManagerEmail" })
        {
            Assert.DoesNotContain($"name=\"Model.{name}\"", page);
        }
    }

    [Fact]
    public async Task Saving_sends_the_contact_and_the_version_and_says_it_was_saved()
    {
        await using var web = new WebHarness();
        var own = web.State.Own = Ana();
        var client = await web.SignedInAsync(Employee);

        var response = await WebHarness.PostFormAsync(client, "/me", "/me", Typed(own));
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(new ContactRequest("300 999 0000", "ana.new@example.com", "Calle 2", 4), web.State.LastContact);
        Assert.Contains("Your contact data was saved.", page);
        Assert.Contains("value=\"Calle 2\"", page);
    }

    [Fact]
    public async Task A_rejected_contact_names_the_fields_and_gives_back_what_was_typed()
    {
        await using var web = new WebHarness();
        var own = web.State.Own = Ana();
        web.State.RejectedFields = ["personal_email"];
        var client = await web.SignedInAsync(Employee);
        var typed = Typed(own);
        typed["Model.PersonalEmail"] = "not-an-email";

        var response = await WebHarness.PostFormAsync(client, "/me", "/me", typed);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Check these fields: Personal email.", page);
        Assert.Contains("value=\"not-an-email\"", page);
    }

    [Fact]
    public async Task A_record_changed_meanwhile_is_told_so_and_offers_the_current_data()
    {
        await using var web = new WebHarness();
        var own = web.State.Own = Ana();
        web.State.OwnConflict = EmployeeProblem.StaleTitle;
        var client = await web.SignedInAsync(Employee);

        var response = await WebHarness.PostFormAsync(client, "/me", "/me", Typed(own));
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Contains("Someone else changed this employee, so nothing was saved.", page);
        Assert.Contains("href=\"/me\"", page);
    }

    [Theory]
    [InlineData("en", "You left the company on 2026-06-01, so your data can no longer be changed.")]
    [InlineData("es", "Dejaste la empresa el 2026-06-01, así que ya no se pueden cambiar tus datos.")]
    public async Task Whoever_left_sees_their_record_without_a_form(string language, string notice)
    {
        await using var web = new WebHarness();
        web.State.Own = Ana(new DateOnly(2026, 6, 1));
        var client = await web.SignedInAsync(Employee, language);

        var page = await WebHarness.GetAsync(client, "/me");

        Assert.Contains(notice, page);
        Assert.Contains("DOC-77", page);
        Assert.DoesNotContain("name=\"Model.Phone\"", page);
    }

    [Theory]
    [InlineData("en", "Your account is not tied to an employee record yet.")]
    [InlineData("es", "Tu cuenta todavía no está vinculada a un registro de empleado.")]
    public async Task An_account_tied_to_nobody_is_told_so(string language, string text)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Employee, language);

        var page = await WebHarness.GetAsync(client, "/me");

        Assert.Contains(text, page);
        Assert.DoesNotContain("name=\"Model.Phone\"", page);
    }

    [Theory]
    [InlineData("hr@andina.example")]
    [InlineData("manager@andina.example")]
    [InlineData("admin@andina.example")]
    [InlineData("platform@corehr.example")]
    public async Task Only_an_employee_has_the_page(string email)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);

        var response = await client.GetAsync("/me");

        Assert.Equal("/not-found", response.Headers.Location!.PathAndQuery());
    }

    [Fact]
    public async Task Without_a_session_the_page_asks_to_sign_in()
    {
        await using var web = new WebHarness();

        var response = await web.CreateClient().GetAsync("/me");

        Assert.StartsWith("/login", response.Headers.Location!.PathAndQuery());
    }

    [Theory]
    [InlineData("employee@andina.example", true)]
    [InlineData("manager@andina.example", false)]
    [InlineData("hr@andina.example", false)]
    public async Task The_menu_offers_the_profile_only_to_an_employee(string email, bool profile)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);

        var page = await WebHarness.GetAsync(client, "/account");

        Assert.Equal(profile, page.Contains("href=\"/me\""));
    }
}

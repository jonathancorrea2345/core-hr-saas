using System.Net;
using System.Text.RegularExpressions;
using CoreHr.Contracts.Employees;

namespace CoreHr.Web.Tests;

public class EmployeeAnonymizationPageTests
{
    private const string Hr = "hr@andina.example";
    private const string Employee = "employee@andina.example";
    private const string Manager = "manager@andina.example";
    private const string Admin = "admin@andina.example";

    private static (WebHarness Web, Guid Id) WithSomeoneWhoLeft()
    {
        var web = new WebHarness();
        web.State.Employees[0].TerminatedOn = new DateOnly(2026, 6, 1);

        return (web, web.State.Employees[0].Id);
    }

    private static async Task<HttpResponseMessage> ConfirmAsync(HttpClient client, Guid id) =>
        await WebHarness.PostFormAsync(client, $"/employees/{id}/anonymize", $"/employees/{id}/anonymize", new()
        {
            ["_handler"] = "anonymization",
            ["Model.Version"] = "1",
        });

    private static async Task<string> TextOf(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("en", "Anonymize")]
    [InlineData("es", "Anonimizar")]
    public async Task The_record_of_who_left_offers_to_anonymize(string language, string text)
    {
        var (web, id) = WithSomeoneWhoLeft();
        await using var _ = web;
        var client = await web.SignedInAsync(Hr, language);

        var page = await WebHarness.GetAsync(client, $"/employees/{id}/edit");

        Assert.Matches($"<a[^>]*href=\"/employees/{id}/anonymize\"[^>]*>{text}</a>", page);
    }

    [Fact]
    public async Task The_record_of_who_still_works_does_not()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);
        var id = web.State.Employees[0].Id;

        var page = await WebHarness.GetAsync(client, $"/employees/{id}/edit");

        Assert.DoesNotContain("/anonymize", page);
    }

    [Theory]
    [InlineData("en", "This cannot be undone.", "Anonymize permanently")]
    [InlineData("es", "No se puede deshacer.", "Anonimizar definitivamente")]
    public async Task The_confirmation_says_it_cannot_be_undone_and_changes_nothing_yet(string language, string warning, string confirm)
    {
        var (web, id) = WithSomeoneWhoLeft();
        await using var _ = web;
        var client = await web.SignedInAsync(Hr, language);

        var page = await WebHarness.GetAsync(client, $"/employees/{id}/anonymize");

        Assert.Contains("Ana Gómez", page);
        Assert.Contains(warning, page);
        Assert.Contains(confirm, page);
        Assert.Null(web.State.LastAnonymization);
    }

    [Theory]
    [InlineData("en", "This employee was anonymized.")]
    [InlineData("es", "Este empleado fue anonimizado.")]
    public async Task Confirming_sends_the_version_and_the_record_then_says_so(string language, string message)
    {
        var (web, id) = WithSomeoneWhoLeft();
        await using var _ = web;
        var client = await web.SignedInAsync(Hr, language);

        var response = await ConfirmAsync(client, id);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.EndsWith($"/employees/{id}/edit", response.Headers.Location?.OriginalString);
        Assert.Equal(1, web.State.LastAnonymization?.Version);
        var record = await WebHarness.GetAsync(client, $"/employees/{id}/edit");
        Assert.Contains(message, record);
        Assert.DoesNotContain("/rehire", record);
        Assert.DoesNotContain("/anonymize", record);
        Assert.Contains($"/employees/{id}/data-export", record);
    }

    [Fact]
    public async Task The_confirmation_of_an_anonymized_employee_has_no_button()
    {
        var (web, id) = WithSomeoneWhoLeft();
        await using var _ = web;
        web.State.Employees[0].IsAnonymized = true;
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, $"/employees/{id}/anonymize");

        Assert.Contains("This employee was anonymized.", page);
        Assert.DoesNotContain("Anonymize permanently", page);
    }

    [Fact]
    public async Task The_rehire_screen_of_an_anonymized_employee_has_no_form()
    {
        var (web, id) = WithSomeoneWhoLeft();
        await using var _ = web;
        web.State.Employees[0].IsAnonymized = true;
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, $"/employees/{id}/rehire");

        Assert.Contains("This employee was anonymized.", page);
        Assert.DoesNotContain("name=\"Model.RehiredOn\"", page);
    }

    [Fact]
    public async Task Who_still_works_cannot_be_confirmed()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, $"/employees/{web.State.Employees[0].Id}/anonymize");

        Assert.Contains("Only someone who left the company can be anonymized.", page);
        Assert.DoesNotContain("Anonymize permanently", page);
    }

    [Theory]
    [InlineData("en", EmployeeProblem.PrivilegedAccountTitle, "A Company Admin has to deactivate it or change its role first.")]
    [InlineData("es", EmployeeProblem.PrivilegedAccountTitle, "Un administrador de empresa debe desactivarla o cambiarle el rol antes.")]
    [InlineData("en", EmployeeProblem.AnonymizedTitle, "This employee was anonymized.")]
    [InlineData("en", EmployeeProblem.NotTerminatedTitle, "Only someone who left the company can be anonymized.")]
    [InlineData("en", EmployeeProblem.StaleTitle, "Open the current data")]
    [InlineData("en", "Something new.", "The employee could not be anonymized.")]
    public async Task A_refusal_of_the_api_is_explained(string language, string title, string message)
    {
        var (web, id) = WithSomeoneWhoLeft();
        await using var _ = web;
        web.State.AnonymizationConflict = title;
        var client = await web.SignedInAsync(Hr, language);

        var page = await TextOf(await ConfirmAsync(client, id));

        Assert.Contains(message, page);
    }

    // Opens the screen, lets something happen to the record, and only then sends the form that was on it.
    private static async Task<HttpResponseMessage> SendLateAsync(
        HttpClient client, string path, Action meanwhile, Dictionary<string, string> fields)
    {
        var page = await WebHarness.GetAsync(client, path);
        fields["__RequestVerificationToken"] = Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        meanwhile();

        return await client.PostAsync(path, new FormUrlEncodedContent(fields));
    }

    [Fact]
    public async Task Confirming_after_someone_else_did_says_it_was_anonymized()
    {
        var (web, id) = WithSomeoneWhoLeft();
        await using var _ = web;
        var client = await web.SignedInAsync(Hr);

        var response = await SendLateAsync(client, $"/employees/{id}/anonymize", () =>
        {
            web.State.Employees[0].IsAnonymized = true;
            web.State.AnonymizationConflict = EmployeeProblem.AnonymizedTitle;
        }, new() { ["_handler"] = "anonymization", ["Model.Version"] = "1" });

        var page = await TextOf(response);
        Assert.Single(Regex.Matches(page, "This employee was anonymized."));
        Assert.DoesNotContain("Anonymize permanently", page);
    }

    [Fact]
    public async Task Confirming_after_a_rehire_says_why_not()
    {
        var (web, id) = WithSomeoneWhoLeft();
        await using var _ = web;
        var client = await web.SignedInAsync(Hr);

        var response = await SendLateAsync(client, $"/employees/{id}/anonymize", () =>
        {
            web.State.Employees[0].TerminatedOn = null;
            web.State.AnonymizationConflict = EmployeeProblem.NotTerminatedTitle;
        }, new() { ["_handler"] = "anonymization", ["Model.Version"] = "1" });

        var page = await TextOf(response);
        Assert.Single(Regex.Matches(page, "Only someone who left the company can be anonymized."));
        Assert.DoesNotContain("Anonymize permanently", page);
    }

    [Fact]
    public async Task Rehiring_from_a_screen_opened_before_the_anonymization_says_so()
    {
        var (web, id) = WithSomeoneWhoLeft();
        await using var _ = web;
        var client = await web.SignedInAsync(Hr);

        var response = await SendLateAsync(client, $"/employees/{id}/rehire", () => web.State.Employees[0].IsAnonymized = true, new()
        {
            ["_handler"] = "rehire",
            ["Model.Version"] = "1",
            ["Model.RehiredOn"] = "2026-07-01",
            ["Model.PositionId"] = web.State.Positions[0].Id.ToString(),
            ["Model.DepartmentId"] = web.State.Departments[0].Id.ToString(),
        });

        var page = await TextOf(response);
        Assert.Single(Regex.Matches(page, "This employee was anonymized."));
        Assert.DoesNotContain("name=\"Model.RehiredOn\"", page);
    }

    [Theory]
    [InlineData(Employee)]
    [InlineData(Manager)]
    [InlineData(Admin)]
    public async Task Another_role_does_not_see_the_screen(string email)
    {
        var (web, id) = WithSomeoneWhoLeft();
        await using var _ = web;
        var client = await web.SignedInAsync(email);

        var response = await client.GetAsync($"/employees/{id}/anonymize");

        Assert.Equal("/not-found", response.Headers.Location?.OriginalString);
    }
}

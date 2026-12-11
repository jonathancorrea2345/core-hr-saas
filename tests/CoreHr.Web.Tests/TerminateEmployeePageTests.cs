using System.Net;
using System.Text.RegularExpressions;

namespace CoreHr.Web.Tests;

public class TerminateEmployeePageTests
{
    private const string Hr = "hr@andina.example";

    private static string Page(FakeApiState.FakeEmployee employee) => $"/employees/{employee.Id}/terminate";

    private static Dictionary<string, string> Typed(FakeApiState.FakeEmployee employee) => new()
    {
        ["_handler"] = "termination",
        ["Model.TerminatedOn"] = "2026-12-01",
        ["Model.Reason"] = "resignation",
        ["Model.NewManagerEmail"] = "luis@andina.example",
        ["Model.Version"] = employee.Version.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    private static async Task<string> BodyAsync(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    [Theory]
    [InlineData("en", "Terminate employee", "Termination date", "Resignation", "Confirm termination")]
    [InlineData("es", "Dar de baja al empleado", "Fecha de baja", "Renuncia", "Confirmar la baja")]
    public async Task The_page_names_the_employee_and_asks_for_date_reason_and_confirmation(
        string language, string title, string date, string reason, string confirm)
    {
        await using var web = new WebHarness();
        var employee = web.State.Employees[0];
        var client = await web.SignedInAsync(Hr, language);

        var page = await WebHarness.GetAsync(client, Page(employee));

        Assert.Contains(title, page);
        Assert.Contains($"{employee.FirstName} {employee.LastName}", page);
        Assert.Contains(date, page);
        Assert.Contains(reason, page);
        Assert.Contains(confirm, page);
        // Today, as the company has it, is what is offered.
        Assert.Contains("value=\"2026-12-07\"", page);
        foreach (var name in new[] { "Model.TerminatedOn", "Model.Reason", "Model.NewManagerEmail", "Model.Version" })
        {
            Assert.Contains($"name=\"{name}\"", page);
        }

        foreach (var value in new[] { "resignation", "dismissal", "contract_end", "retirement", "death", "other" })
        {
            Assert.Contains($"<option value=\"{value}\"", page);
        }
    }

    [Fact]
    public async Task Confirming_sends_what_was_typed_and_the_list_tells_it()
    {
        await using var web = new WebHarness();
        var employee = web.State.Employees[0];
        var client = await web.SignedInAsync(Hr);

        var response = await WebHarness.PostFormAsync(client, Page(employee), Page(employee), Typed(employee));

        Assert.Equal("/employees?terminated=true", response.Headers.Location!.PathAndQuery());
        Assert.Equal(
            (new DateOnly(2026, 12, 1), "resignation", "luis@andina.example", 1),
            (web.State.LastTermination!.TerminatedOn, web.State.LastTermination.Reason, web.State.LastTermination.NewManagerEmail, web.State.LastTermination.Version));
        Assert.Equal(new DateOnly(2026, 12, 1), employee.TerminatedOn);
        Assert.Contains("The employee was terminated.", await WebHarness.GetAsync(client, "/employees?terminated=true"));
    }

    [Fact]
    public async Task A_blank_new_manager_is_sent_as_none()
    {
        await using var web = new WebHarness();
        var employee = web.State.Employees[0];
        var client = await web.SignedInAsync(Hr);
        var typed = Typed(employee);
        typed["Model.NewManagerEmail"] = "  ";

        await WebHarness.PostFormAsync(client, Page(employee), Page(employee), typed);

        Assert.Null(web.State.LastTermination!.NewManagerEmail);
    }

    [Fact]
    public async Task Rejected_fields_are_named_and_what_was_typed_stays()
    {
        await using var web = new WebHarness();
        var employee = web.State.Employees[0];
        var client = await web.SignedInAsync(Hr);
        web.State.RejectedFields = ["terminated_on", "new_manager"];

        var response = await WebHarness.PostFormAsync(client, Page(employee), Page(employee), Typed(employee));
        var page = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Check these fields: Termination date, New manager's work email.", page);
        Assert.Contains("value=\"2026-12-01\"", page);
        Assert.Contains("value=\"luis@andina.example\"", page);
        Assert.Matches("<option value=\"resignation\" selected", page);
        Assert.Null(employee.TerminatedOn);
    }

    [Fact]
    public async Task A_new_manager_that_is_not_allowed_is_explained_on_its_own()
    {
        await using var web = new WebHarness();
        var employee = web.State.Employees[0];
        var client = await web.SignedInAsync(Hr);
        web.State.RejectedFields = ["new_manager"];

        var page = await BodyAsync(await WebHarness.PostFormAsync(client, Page(employee), Page(employee), Typed(employee)));

        Assert.Contains("The new manager is required when there are direct reports", page);
        Assert.DoesNotContain("Check these fields", page);
    }

    [Fact]
    public async Task Someone_else_having_changed_the_employee_says_so_and_offers_the_current_data()
    {
        await using var web = new WebHarness();
        var employee = web.State.Employees[0];
        var client = await web.SignedInAsync(Hr);
        var typed = Typed(employee);
        employee.Version++;

        var page = await BodyAsync(await WebHarness.PostFormAsync(client, Page(employee), Page(employee), typed));

        Assert.Contains("Someone else changed this employee, so nothing was saved.", page);
        Assert.Contains($"href=\"{Page(employee)}\"", page);
        Assert.Null(employee.TerminatedOn);
    }

    [Fact]
    public async Task Confirming_after_the_employee_already_left_explains_it_instead_of_failing()
    {
        await using var web = new WebHarness();
        var employee = web.State.Employees[0];
        var client = await web.SignedInAsync(Hr);
        var typed = Typed(employee);

        // The screen was opened, then a double click or someone else terminated the employee, and only then was it sent.
        var opened = await WebHarness.GetAsync(client, Page(employee));
        typed["__RequestVerificationToken"] = Regex.Match(opened, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        employee.TerminatedOn = new DateOnly(2026, 12, 1);
        var response = await client.PostAsync(Page(employee), new FormUrlEncodedContent(typed));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await BodyAsync(response);
        Assert.Contains("already left the company", page);
        // Said once: the notice with the name, not also the short error.
        Assert.Single(Regex.Matches(page, "already left the company"));
    }

    [Fact]
    public async Task Whoever_already_left_gets_no_form()
    {
        await using var web = new WebHarness();
        var employee = web.State.Employees[0];
        employee.TerminatedOn = new DateOnly(2026, 6, 1);
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, Page(employee));

        Assert.Contains($"{employee.FirstName} {employee.LastName} already left the company.", page);
        Assert.DoesNotContain("name=\"Model.Reason\"", page);
    }

    [Fact]
    public async Task An_unknown_employee_goes_back_to_the_list()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var response = await client.GetAsync($"/employees/{Guid.NewGuid()}/terminate");

        Assert.Equal("/employees?error=not-found", response.Headers.Location!.PathAndQuery());
    }

    [Fact]
    public async Task The_record_of_an_active_employee_leads_to_the_termination()
    {
        await using var web = new WebHarness();
        var employee = web.State.Employees[0];
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, $"/employees/{employee.Id}/edit");

        Assert.Contains($"href=\"{Page(employee)}\"", page);
    }

    [Theory]
    [InlineData("en", "left the company on 2026-06-01")]
    [InlineData("es", "dejó la empresa el 2026-06-01")]
    public async Task The_record_of_whoever_left_cannot_be_edited_and_says_when_they_left(string language, string text)
    {
        await using var web = new WebHarness();
        var employee = web.State.Employees[0];
        employee.TerminatedOn = new DateOnly(2026, 6, 1);
        var client = await web.SignedInAsync(Hr, language);

        var page = await WebHarness.GetAsync(client, $"/employees/{employee.Id}/edit");

        Assert.Contains(text, page);
        Assert.DoesNotContain("name=\"Model.FirstName\"", page);
        Assert.DoesNotContain(Page(employee), page);
    }

    [Theory]
    [InlineData("en", "Left the company (Retirement)")]
    [InlineData("es", "Dejó la empresa (Jubilación)")]
    public async Task The_history_shows_the_termination_with_its_reason_above_what_came_before(string language, string text)
    {
        await using var web = new WebHarness();
        var employee = web.State.Employees[0];
        employee.TerminatedOn = new DateOnly(2026, 6, 1);
        employee.History.Add(new(new DateOnly(2026, 6, 1), string.Empty, string.Empty, null, "termination", "retirement"));
        employee.History.Add(new(new DateOnly(2026, 1, 10), "Analyst", "Sales", null));
        var client = await web.SignedInAsync(Hr, language);

        var page = await WebHarness.GetAsync(client, $"/employees/{employee.Id}/edit");

        Assert.Contains(text, page);
        Assert.True(page.IndexOf(text, StringComparison.Ordinal) < page.IndexOf("Analyst", StringComparison.Ordinal));
    }
}

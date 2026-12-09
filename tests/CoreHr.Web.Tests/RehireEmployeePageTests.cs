using System.Net;

namespace CoreHr.Web.Tests;

public class RehireEmployeePageTests
{
    private const string Hr = "hr@andina.example";

    private static string Page(FakeApiState.FakeEmployee employee) => $"/employees/{employee.Id}/rehire";

    private static FakeApiState.FakeEmployee Left(WebHarness web)
    {
        var employee = web.State.Employees[0];
        employee.TerminatedOn = new DateOnly(2026, 6, 1);
        employee.History.Add(new(new DateOnly(2026, 6, 1), string.Empty, string.Empty, null, "termination", "resignation"));
        return employee;
    }

    private static Dictionary<string, string> Typed(WebHarness web, FakeApiState.FakeEmployee employee) => new()
    {
        ["_handler"] = "rehire",
        ["Model.RehiredOn"] = "2026-12-01",
        ["Model.PositionId"] = web.State.Positions[1].Id.ToString(),
        ["Model.DepartmentId"] = web.State.Departments[1].Id.ToString(),
        ["Model.ManagerEmail"] = "luis@andina.example",
        ["Model.Version"] = employee.Version.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    private static async Task<string> BodyAsync(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    [Theory]
    [InlineData("en", "Rehire employee", "Rehire date", "Confirm rehire", "the termination is annulled", "do not come back")]
    [InlineData("es", "Reingresar al empleado", "Fecha de reingreso", "Confirmar el reingreso", "la baja se anula", "no vuelven")]
    public async Task The_page_names_the_employee_and_asks_for_date_position_department_and_manager(
        string language, string title, string date, string confirm, string annulment, string reports)
    {
        await using var web = new WebHarness();
        var employee = Left(web);
        var client = await web.SignedInAsync(Hr, language);

        var page = await WebHarness.GetAsync(client, Page(employee));

        Assert.Contains(title, page);
        Assert.Contains($"{employee.FirstName} {employee.LastName}", page);
        Assert.Contains(date, page);
        Assert.Contains(confirm, page);
        Assert.Contains(annulment, page);
        Assert.Contains(reports, page);
        // Today, as the company has it, is what is offered.
        Assert.Contains("value=\"2026-12-07\"", page);
        foreach (var name in new[] { "Model.RehiredOn", "Model.PositionId", "Model.DepartmentId", "Model.ManagerEmail", "Model.Version" })
        {
            Assert.Contains($"name=\"{name}\"", page);
        }

        foreach (var position in web.State.Positions)
        {
            Assert.Contains($"<option value=\"{position.Id}\"", page);
        }

        foreach (var department in web.State.Departments)
        {
            Assert.Contains($"<option value=\"{department.Id}\"", page);
        }
    }

    [Fact]
    public async Task Confirming_sends_what_was_typed_and_the_list_tells_it()
    {
        await using var web = new WebHarness();
        var employee = Left(web);
        var client = await web.SignedInAsync(Hr);
        var typed = Typed(web, employee);

        var response = await WebHarness.PostFormAsync(client, Page(employee), Page(employee), typed);

        Assert.Equal("/employees?rehired=true", response.Headers.Location!.PathAndQuery());
        Assert.Equal(
            (new DateOnly(2026, 12, 1), web.State.Positions[1].Id, web.State.Departments[1].Id, "luis@andina.example", 1),
            (web.State.LastRehire!.RehiredOn, web.State.LastRehire.PositionId, web.State.LastRehire.DepartmentId, web.State.LastRehire.ManagerEmail, web.State.LastRehire.Version));
        Assert.Null(employee.TerminatedOn);
        Assert.Contains("The employee was rehired.", await WebHarness.GetAsync(client, "/employees?rehired=true"));
    }

    [Fact]
    public async Task A_blank_manager_is_sent_as_none()
    {
        await using var web = new WebHarness();
        var employee = Left(web);
        var client = await web.SignedInAsync(Hr);
        var typed = Typed(web, employee);
        typed["Model.ManagerEmail"] = "  ";

        await WebHarness.PostFormAsync(client, Page(employee), Page(employee), typed);

        Assert.Null(web.State.LastRehire!.ManagerEmail);
    }

    [Fact]
    public async Task Rejected_fields_are_named_and_what_was_typed_stays()
    {
        await using var web = new WebHarness();
        var employee = Left(web);
        var client = await web.SignedInAsync(Hr);
        web.State.RejectedFields = ["rehired_on", "manager"];
        var typed = Typed(web, employee);

        var response = await WebHarness.PostFormAsync(client, Page(employee), Page(employee), typed);
        var page = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Check these fields: Rehire date, Manager's work email.", page);
        Assert.Contains("value=\"2026-12-01\"", page);
        Assert.Contains("value=\"luis@andina.example\"", page);
        Assert.Contains($"<option value=\"{typed["Model.PositionId"]}\" selected", page);
        Assert.Contains($"<option value=\"{typed["Model.DepartmentId"]}\" selected", page);
        Assert.NotNull(employee.TerminatedOn);
    }

    [Fact]
    public async Task Someone_else_having_changed_the_employee_says_so_and_offers_the_current_data()
    {
        await using var web = new WebHarness();
        var employee = Left(web);
        var client = await web.SignedInAsync(Hr);
        var typed = Typed(web, employee);
        employee.Version++;

        var page = await BodyAsync(await WebHarness.PostFormAsync(client, Page(employee), Page(employee), typed));

        Assert.Contains("Someone else changed this employee, so nothing was saved.", page);
        Assert.Contains($"href=\"{Page(employee)}\"", page);
        Assert.NotNull(employee.TerminatedOn);
    }

    [Fact]
    public async Task Whoever_has_not_left_gets_no_form()
    {
        await using var web = new WebHarness();
        var employee = web.State.Employees[0];
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, Page(employee));

        Assert.Contains($"{employee.FirstName} {employee.LastName} has not left the company.", page);
        Assert.DoesNotContain("name=\"Model.RehiredOn\"", page);
    }

    [Fact]
    public async Task An_unknown_employee_goes_back_to_the_list()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var response = await client.GetAsync($"/employees/{Guid.NewGuid()}/rehire");

        Assert.Equal("/employees?error=not-found", response.Headers.Location!.PathAndQuery());
    }

    [Fact]
    public async Task The_record_of_whoever_left_leads_to_the_rehire_and_the_one_of_an_active_employee_does_not()
    {
        await using var web = new WebHarness();
        var left = Left(web);
        var active = web.State.Employees[1];
        var client = await web.SignedInAsync(Hr);

        Assert.Contains($"href=\"{Page(left)}\"", await WebHarness.GetAsync(client, $"/employees/{left.Id}/edit"));
        Assert.DoesNotContain(Page(active), await WebHarness.GetAsync(client, $"/employees/{active.Id}/edit"));
    }

    [Fact]
    public async Task The_history_shows_the_rehire_above_the_termination()
    {
        await using var web = new WebHarness();
        var employee = Left(web);
        var client = await web.SignedInAsync(Hr);
        var typed = Typed(web, employee);
        await WebHarness.PostFormAsync(client, Page(employee), Page(employee), typed);

        var page = await WebHarness.GetAsync(client, $"/employees/{employee.Id}/edit");

        Assert.Contains(web.State.Positions[1].Name, page);
        Assert.Contains("Left the company (Resignation)", page);
        Assert.True(page.IndexOf(web.State.Positions[1].Name, StringComparison.Ordinal) < page.IndexOf("Left the company (Resignation)", StringComparison.Ordinal));
    }
}

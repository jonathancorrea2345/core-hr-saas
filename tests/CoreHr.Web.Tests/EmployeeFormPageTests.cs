using System.Net;
using System.Text.RegularExpressions;

namespace CoreHr.Web.Tests;

public class EmployeeFormPageTests
{
    private const string Hr = "hr@andina.example";
    private const string New = "/employees/new";

    private static Dictionary<string, string> Typed(WebHarness web) => new()
    {
        ["_handler"] = "employee",
        ["Model.FirstName"] = "Marta",
        ["Model.LastName"] = "Ruiz",
        ["Model.DocumentTypeId"] = web.State.DocumentTypes[1].Id.ToString(),
        ["Model.DocumentNumber"] = "ZX-9",
        ["Model.WorkEmail"] = "marta@andina.example",
        ["Model.HireDate"] = "2026-04-15",
        ["Model.PositionId"] = web.State.Positions[1].Id.ToString(),
        ["Model.DepartmentId"] = web.State.Departments[1].Id.ToString(),
        ["Model.Phone"] = "300 123",
        ["Model.PersonalEmail"] = "marta@home.example",
        ["Model.Address"] = "Calle 10 # 4-20",
        ["Model.Version"] = "1",
        ["Model.ManagerEmail"] = "luis@andina.example",
    };

    private static void AssertKept(WebHarness web, string page)
    {
        foreach (var text in new[] { "Marta", "Ruiz", "ZX-9", "marta@andina.example", "2026-04-15", "300 123", "marta@home.example", "Calle 10 # 4-20", "luis@andina.example" })
        {
            Assert.Contains($"value=\"{text}\"", page);
        }

        foreach (var id in new[] { web.State.DocumentTypes[1].Id, web.State.Positions[1].Id, web.State.Departments[1].Id })
        {
            Assert.Matches(new Regex($"<option value=\"{id}\" selected"), page);
        }
    }

    private static async Task<string> BodyAsync(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    [Theory]
    [InlineData("en", "New employee", "Hire date", "Phone (optional)")]
    [InlineData("es", "Nuevo empleado", "Fecha de ingreso", "Teléfono (opcional)")]
    public async Task The_list_leads_to_a_form_with_every_field(string language, string title, string date, string optional)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr, language);

        var list = await WebHarness.GetAsync(client, "/employees");
        var form = await WebHarness.GetAsync(client, New);

        Assert.Contains($"href=\"{New}\"", list);
        Assert.Contains(title, form);
        Assert.Contains(date, form);
        Assert.Contains(optional, form);
        foreach (var name in Typed(web).Keys.Where(key => key.StartsWith("Model.", StringComparison.Ordinal)))
        {
            Assert.Contains($"name=\"{name}\"", form);
        }

        foreach (var type in web.State.DocumentTypes)
        {
            Assert.Contains($"<option value=\"{type.Id}\"", form);
        }
    }

    [Fact]
    public async Task Registering_an_employee_confirms_it_and_the_list_shows_it()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var response = await WebHarness.PostFormAsync(client, New, New, Typed(web));

        Assert.Equal("/employees?created=true", response.Headers.Location!.PathAndQuery());
        var created = web.State.Employees.Single(e => e.LastName == "Ruiz");
        Assert.Equal(
            ("ZX-9", "300 123", "Calle 10 # 4-20", new DateOnly(2026, 4, 15)),
            (created.DocumentNumber, created.Phone, created.Address, created.HireDate));
        var list = await WebHarness.GetAsync(client, "/employees?created=true");
        Assert.Contains("The employee was registered.", list);
        Assert.Contains("Ruiz, Marta", list);
    }

    [Theory]
    [InlineData("ana@andina.example", "AB-1", "en", "Another employee already has this work email.")]
    [InlineData("marta@andina.example", "DOC-1", "en", "Another employee already has this document.")]
    [InlineData("ana@andina.example", "AB-1", "es", "Otro empleado ya tiene este correo laboral.")]
    public async Task A_repeated_value_explains_why_and_keeps_what_was_typed(
        string email, string document, string language, string reason)
    {
        await using var web = new WebHarness();
        web.State.Employees[0].DocumentTypeId = web.State.DocumentTypes[1].Id;
        var client = await web.SignedInAsync(Hr, language);
        var typed = Typed(web);
        typed["Model.WorkEmail"] = email;
        typed["Model.DocumentNumber"] = document;

        var response = await WebHarness.PostFormAsync(client, New, New, typed);
        var page = await BodyAsync(response);

        // The page comes back in the answer itself: nothing that was typed goes through an address.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(reason, page);
        Assert.Contains("value=\"Marta\"", page);
        Assert.Contains($"value=\"{email}\"", page);
        Assert.Contains("value=\"Calle 10 # 4-20\"", page);
        Assert.Equal(2, web.State.Employees.Count);
    }

    [Fact]
    public async Task Invalid_fields_are_named_and_everything_typed_stays()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);
        web.State.RejectedFields = ["hire_date", "personal_email"];

        var response = await WebHarness.PostFormAsync(client, New, New, Typed(web));
        var page = await BodyAsync(response);

        Assert.Contains("Check these fields: Hire date, Personal email.", page);
        AssertKept(web, page);
    }

    [Fact]
    public async Task Departments_with_the_same_name_are_told_apart_by_their_parents()
    {
        await using var web = new WebHarness();
        var finance = new FakeApiState.FakeDepartment("Support", web.State.Departments[0].Id);
        var sales = new FakeApiState.FakeDepartment("Support", web.State.Departments[1].Id);
        web.State.Departments.AddRange([finance, sales]);
        web.State.Employees[0].DepartmentId = sales.Id;
        var client = await web.SignedInAsync(Hr);

        var form = await WebHarness.GetAsync(client, New);
        var list = await WebHarness.GetAsync(client, "/employees");

        foreach (var page in new[] { form, list })
        {
            Assert.Contains($">Finance / Support</option>", page);
            Assert.Contains($">Sales / Support</option>", page);
            // Each one sits right after its parent, in the order the API gives.
            Assert.True(page.IndexOf(finance.Id.ToString(), StringComparison.Ordinal)
                < page.IndexOf(web.State.Departments[1].Id.ToString(), StringComparison.Ordinal));
        }

        Assert.Contains("data-label=\"Department\">Sales / Support</td>", list);
    }

    [Fact]
    public async Task When_the_api_is_down_the_choices_stay_with_the_rest_of_what_was_typed()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);
        var typed = Typed(web);
        web.State.Unreachable = true;

        var page = await BodyAsync(await WebHarness.PostFormAsync(client, New, New, typed));

        Assert.Contains("Current selection", page);
        AssertKept(web, page);
        Assert.Equal(2, web.State.Employees.Count);
    }

    // ---- Editing

    [Fact]
    public async Task Editing_shows_the_current_data_and_saves_the_changes()
    {
        await using var web = new WebHarness();
        var ana = web.State.Employees[0];
        var path = $"/employees/{ana.Id}/edit";
        var position = ana.PositionId;
        var client = await web.SignedInAsync(Hr);

        var list = await WebHarness.GetAsync(client, "/employees");
        var form = await WebHarness.GetAsync(client, path);
        var response = await WebHarness.PostFormAsync(client, path, path, Typed(web));

        Assert.Contains($"href=\"{path}\"", list);
        Assert.Contains("Edit employee", form);
        Assert.Contains("value=\"Gómez\"", form);
        Assert.Contains("value=\"DOC-1\"", form);
        Assert.Contains("value=\"2026-01-10\"", form);
        Assert.Matches(new Regex($"<option value=\"{position}\" selected"), form);
        Assert.Equal("/employees?saved=true", response.Headers.Location!.PathAndQuery());
        Assert.Equal(("Ruiz", "ZX-9", web.State.Positions[1].Id), (ana.LastName, ana.DocumentNumber, ana.PositionId));
        Assert.Contains("The changes were saved.", await WebHarness.GetAsync(client, "/employees?saved=true"));
    }

    [Fact]
    public async Task A_refused_edit_keeps_what_was_typed_instead_of_the_stored_data()
    {
        await using var web = new WebHarness();
        var path = $"/employees/{web.State.Employees[0].Id}/edit";
        var client = await web.SignedInAsync(Hr);
        web.State.RejectedFields = ["phone"];

        var page = await BodyAsync(await WebHarness.PostFormAsync(client, path, path, Typed(web)));

        Assert.Contains("Check these fields: Phone.", page);
        AssertKept(web, page);
        Assert.DoesNotContain("value=\"Gómez\"", page);
    }

    [Theory]
    [InlineData("en", "Someone else changed this employee", "Open the current data")]
    [InlineData("es", "Otra persona cambió este empleado", "Abrir los datos actuales")]
    public async Task An_edit_over_older_data_warns_keeps_what_was_typed_and_offers_the_current_data(
        string language, string warning, string reopen)
    {
        await using var web = new WebHarness();
        var ana = web.State.Employees[0];
        var path = $"/employees/{ana.Id}/edit";
        var client = await web.SignedInAsync(Hr, language);
        var form = await WebHarness.GetAsync(client, path);
        ana.LastName = "Changed";
        ana.Version = 2;

        var page = await BodyAsync(await WebHarness.PostFormAsync(client, path, path, Typed(web)));

        Assert.Matches(new Regex("<input type=\"hidden\" name=\"Model.Version\" value=\"1\""), form);
        Assert.Contains(warning, page);
        Assert.Matches(new Regex($"<a[^>]*href=\"{path}\"[^>]*>{reopen}</a>"), page);
        AssertKept(web, page);
        // Saving again stays rejected until the current data is opened.
        Assert.Matches(new Regex("name=\"Model.Version\" value=\"1\""), page);
        Assert.Equal("Changed", ana.LastName);
    }

    [Fact]
    public async Task A_form_without_a_version_is_told_apart_as_outdated_data()
    {
        await using var web = new WebHarness();
        var path = $"/employees/{web.State.Employees[0].Id}/edit";
        var client = await web.SignedInAsync(Hr);
        var typed = Typed(web);
        typed.Remove("Model.Version");

        var page = await BodyAsync(await WebHarness.PostFormAsync(client, path, path, typed));

        Assert.Contains("Someone else changed this employee", page);
        Assert.Contains("Open the current data", page);
        Assert.DoesNotContain("Check these fields", page);
        AssertKept(web, page);
    }

    [Theory]
    [InlineData("en", "Manager's work email (optional)", "Current manager: Luis Pérez")]
    [InlineData("es", "Correo laboral del jefe (opcional)", "Jefe actual: Luis Pérez")]
    public async Task Editing_shows_the_manager_and_saving_keeps_it(string language, string label, string current)
    {
        await using var web = new WebHarness();
        var (ana, luis) = (web.State.Employees[0], web.State.Employees[1]);
        ana.ManagerId = luis.Id;
        var path = $"/employees/{ana.Id}/edit";
        var client = await web.SignedInAsync(Hr, language);

        var form = await BodyAsync(await client.GetAsync(path));
        // Sends back exactly what the form holds.
        var typed = Typed(web);
        typed["Model.ManagerEmail"] = Regex.Match(form, "name=\"Model.ManagerEmail\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;
        var response = await WebHarness.PostFormAsync(client, path, path, typed);

        Assert.Contains(label, form);
        Assert.Contains(current, form);
        Assert.Equal(luis.WorkEmail, typed["Model.ManagerEmail"]);
        Assert.Equal("/employees?saved=true", response.Headers.Location!.PathAndQuery());
        Assert.Equal(luis.Id, ana.ManagerId);
    }

    [Fact]
    public async Task Leaving_the_manager_empty_removes_it()
    {
        await using var web = new WebHarness();
        var ana = web.State.Employees[0];
        ana.ManagerId = web.State.Employees[1].Id;
        var path = $"/employees/{ana.Id}/edit";
        var client = await web.SignedInAsync(Hr);
        var typed = Typed(web);
        typed["Model.ManagerEmail"] = "";

        var response = await WebHarness.PostFormAsync(client, path, path, typed);

        Assert.Equal("/employees?saved=true", response.Headers.Location!.PathAndQuery());
        Assert.Null(ana.ManagerId);
    }

    [Theory]
    [InlineData("en", "luis@andina.example", "The manager cannot be the employee or someone who reports to them.")]
    [InlineData("es", "luis@andina.example", "El jefe no puede ser la misma persona ni alguien que le reporta.")]
    [InlineData("en", "nobody@andina.example", "Check these fields: Manager's work email.")]
    [InlineData("es", "nobody@andina.example", "Revisa estos campos: Correo laboral del jefe.")]
    public async Task A_refused_manager_is_explained_and_everything_typed_stays(string language, string email, string reason)
    {
        await using var web = new WebHarness();
        var (ana, luis) = (web.State.Employees[0], web.State.Employees[1]);
        // Luis already reports to Ana, so he cannot be her manager.
        luis.ManagerId = ana.Id;
        var path = $"/employees/{ana.Id}/edit";
        var client = await web.SignedInAsync(Hr, language);
        var typed = Typed(web);
        typed["Model.ManagerEmail"] = email;
        typed["Model.ManagerName"] = "Carla Soto";

        var page = await BodyAsync(await WebHarness.PostFormAsync(client, path, path, typed));

        Assert.Contains(reason, page);
        Assert.Contains($"value=\"{email}\"", page);
        Assert.Contains("value=\"Ruiz\"", page);
        Assert.Contains("Carla Soto", page);
        Assert.Null(ana.ManagerId);
    }

    [Theory]
    [InlineData("en", "Effective date of the change", "History", "6/1/2026")]
    [InlineData("es", "Fecha de vigencia del cambio", "Historial", "1/6/2026")]
    public async Task Editing_offers_today_as_the_effective_date_and_shows_the_history(
        string language, string label, string heading, string june)
    {
        await using var web = new WebHarness();
        var ana = web.State.Employees[0];
        ana.History.Add(new(new DateOnly(2026, 6, 1), "Analyst", "Operations / Warehouse", "Carla Soto"));
        ana.History.Add(new(new DateOnly(2026, 1, 10), "Assistant", "Operations", null));
        var client = await web.SignedInAsync(Hr, language);

        var page = await BodyAsync(await client.GetAsync($"/employees/{ana.Id}/edit"));

        Assert.Contains(label, page);
        Assert.Matches(new Regex("name=\"Model.EffectiveFrom\"[^>]*value=\"2026-12-07\""), page);
        Assert.Contains($">{heading}<", page);
        var rows = Regex.Matches(page, "<tr role=\"row\">(.*?)</tr>", RegexOptions.Singleline)
            .Select(row => Regex.Matches(row.Groups[1].Value, "<td[^>]*>(.*?)</td>", RegexOptions.Singleline)
                .Select(cell => cell.Groups[1].Value.Trim()).ToArray())
            .Where(cells => cells.Length > 0)
            .ToList();
        Assert.Equal(2, rows.Count);
        Assert.Equal([june, "Analyst", "Operations / Warehouse", "Carla Soto"], rows[0]);
        Assert.Equal(["Assistant", "Operations", "—"], rows[1][1..]);
    }

    [Fact]
    public async Task A_new_employee_has_neither_effective_date_nor_history()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var page = await BodyAsync(await client.GetAsync(New));

        Assert.DoesNotContain("Model.EffectiveFrom", page);
        Assert.DoesNotContain(">History<", page);
    }

    [Theory]
    [InlineData("2026-05-01", "2026-05-01")]
    // What cannot be read must not become today without saying so: the API gets a date it will refuse.
    [InlineData("yesterday", "0001-01-01")]
    [InlineData("", null)]
    public async Task The_effective_date_typed_reaches_the_api(string typed, string? received)
    {
        await using var web = new WebHarness();
        var path = $"/employees/{web.State.Employees[0].Id}/edit";
        var client = await web.SignedInAsync(Hr);
        var form = Typed(web);
        form["Model.EffectiveFrom"] = typed;

        await WebHarness.PostFormAsync(client, path, path, form);

        Assert.Equal(received, web.State.LastEffectiveFrom?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("en", "Check these fields: Effective date of the change.")]
    [InlineData("es", "Revisa estos campos: Fecha de vigencia del cambio.")]
    public async Task A_refused_date_is_named_and_what_was_typed_and_the_history_stay(string language, string reason)
    {
        await using var web = new WebHarness();
        var ana = web.State.Employees[0];
        ana.History.Add(new(new DateOnly(2026, 1, 10), "Assistant", "Operations", null));
        var path = $"/employees/{ana.Id}/edit";
        var client = await web.SignedInAsync(Hr, language);
        web.State.RejectedFields = ["effective_from"];
        var form = Typed(web);
        form["Model.EffectiveFrom"] = "2027-01-01";

        var page = await BodyAsync(await WebHarness.PostFormAsync(client, path, path, form));

        Assert.Contains(reason, page);
        Assert.Contains("value=\"2027-01-01\"", page);
        Assert.Contains("value=\"Ruiz\"", page);
        Assert.Contains("Assistant", page);
    }

    [Fact]
    public async Task An_employee_that_is_not_there_is_reported_on_the_list()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, $"/employees/{Guid.NewGuid()}/edit");

        Assert.Contains("The employee does not exist.", page);
        Assert.Contains("Pérez, Luis", page);
    }

    [Theory]
    [InlineData("admin@andina.example")]
    [InlineData("platform@corehr.example")]
    public async Task Other_roles_cannot_open_or_send_the_forms(string email)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);
        var calls = web.State.Calls.Count;
        var edit = $"/employees/{web.State.Employees[0].Id}/edit";

        var responses = new[]
        {
            await client.GetAsync(New),
            await client.GetAsync(edit),
            await client.PostAsync(New, new FormUrlEncodedContent(Typed(web))),
            await client.PostAsync(edit, new FormUrlEncodedContent(Typed(web))),
        };

        Assert.All(responses, response => Assert.Equal("/not-found", response.Headers.Location!.PathAndQuery()));
        Assert.Equal(calls, web.State.Calls.Count);
    }
}

internal static class LocationExtensions
{
    // A redirect from a page is absolute and one from an endpoint is not.
    public static string PathAndQuery(this Uri location) =>
        location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
}

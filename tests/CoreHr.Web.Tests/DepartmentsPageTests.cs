using System.Net;
using System.Text.RegularExpressions;

namespace CoreHr.Web.Tests;

public class DepartmentsPageTests
{
    private const string Hr = "hr@andina.example";

    private static FakeApiState.FakeDepartment Finance(WebHarness web) => web.State.Departments.Single(d => d.Name == "Finance");

    private static FakeApiState.FakeDepartment Sales(WebHarness web) => web.State.Departments.Single(d => d.Name == "Sales");

    private static FakeApiState.FakeDepartment AddChild(WebHarness web, string name, FakeApiState.FakeDepartment parent)
    {
        var child = new FakeApiState.FakeDepartment(name, parent.Id);
        web.State.Departments.Add(child);

        return child;
    }

    // The HTML of the form that posts to the given path, so a test looks only at that form.
    private static string FormTo(string page, string action) =>
        Regex.Match(page, $"<form[^>]*action=\"{Regex.Escape(action)}\".*?</form>", RegexOptions.Singleline).Value;

    // ---- The tree

    [Fact]
    public async Task HR_sees_the_departments_nested_under_their_parents()
    {
        await using var web = new WebHarness();
        AddChild(web, "Treasury", Finance(web));
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/departments");

        Assert.Contains("Sales", page);
        Assert.Matches(new Regex("Finance.*?<ul[^>]*>.*?Treasury", RegexOptions.Singleline), page);
    }

    [Fact]
    public async Task The_parent_options_of_a_department_leave_out_itself_and_its_descendants()
    {
        await using var web = new WebHarness();
        var finance = Finance(web);
        var treasury = AddChild(web, "Treasury", finance);
        var sales = Sales(web);
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/departments");
        var form = FormTo(page, $"/departments/{finance.Id}/update");

        Assert.Contains($"value=\"{sales.Id}\"", form);
        Assert.DoesNotContain($"value=\"{finance.Id}\"", form);
        Assert.DoesNotContain($"value=\"{treasury.Id}\"", form);
    }

    [Fact]
    public async Task The_current_parent_is_the_selected_option()
    {
        await using var web = new WebHarness();
        var finance = Finance(web);
        var treasury = AddChild(web, "Treasury", finance);
        var client = await web.SignedInAsync(Hr);

        var form = FormTo(await WebHarness.GetAsync(client, "/departments"), $"/departments/{treasury.Id}/update");

        Assert.Matches(new Regex($"<option[^>]*value=\"{finance.Id}\"[^>]*selected|<option[^>]*selected[^>]*value=\"{finance.Id}\""), form);
    }

    // ---- Create, rename, move

    [Fact]
    public async Task Creating_a_department_confirms_it_and_the_tree_shows_it()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var response = await WebHarness.PostFormAsync(client, "/departments", "/departments/create", new() { ["name"] = "Legal", ["parentId"] = "" });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/departments?created=true", response.Headers.Location.OriginalString);
        Assert.Contains("The department was created.", page);
        Assert.Contains("Legal", page);
        Assert.Contains(web.State.Departments, d => d.Name == "Legal" && d.ParentId is null);
    }

    [Fact]
    public async Task A_new_department_can_go_under_a_parent()
    {
        await using var web = new WebHarness();
        var finance = Finance(web);
        var client = await web.SignedInAsync(Hr);

        await WebHarness.PostFormAsync(client, "/departments", "/departments/create", new() { ["name"] = "Treasury", ["parentId"] = finance.Id.ToString() });

        Assert.Contains(web.State.Departments, d => d.Name == "Treasury" && d.ParentId == finance.Id);
    }

    [Fact]
    public async Task Renaming_and_moving_a_department_confirms_it()
    {
        await using var web = new WebHarness();
        var finance = Finance(web);
        var sales = Sales(web);
        var client = await web.SignedInAsync(Hr);

        var response = await WebHarness.PostFormAsync(
            client, "/departments", $"/departments/{finance.Id}/update", new() { ["name"] = "Accounting", ["parentId"] = sales.Id.ToString() });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/departments?updated=true", response.Headers.Location.OriginalString);
        Assert.Contains("The department was updated.", page);
        Assert.Equal("Accounting", finance.Name);
        Assert.Equal(sales.Id, finance.ParentId);
    }

    // ---- What the API refuses

    [Theory]
    [InlineData("Sales", "duplicate-name", "already exists")]
    [InlineData("  ", "invalid-name", "at most 100")]
    public async Task A_refused_creation_explains_why_and_creates_nothing(string name, string code, string text)
    {
        await using var web = new WebHarness();
        var count = web.State.Departments.Count;
        var client = await web.SignedInAsync(Hr);

        var response = await WebHarness.PostFormAsync(client, "/departments", "/departments/create", new() { ["name"] = name, ["parentId"] = "" });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal($"/departments?error={code}", response.Headers.Location.OriginalString);
        Assert.Contains(text, page);
        Assert.Equal(count, web.State.Departments.Count);
    }

    [Fact]
    public async Task A_parent_that_does_not_exist_is_reported()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var response = await WebHarness.PostFormAsync(
            client, "/departments", "/departments/create", new() { ["name"] = "Legal", ["parentId"] = Guid.NewGuid().ToString() });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/departments?error=parent-not-found", response.Headers.Location.OriginalString);
        Assert.Contains("parent department does not exist", page);
    }

    [Fact]
    public async Task Moving_a_department_under_a_descendant_is_refused_with_the_reason_and_changes_nothing()
    {
        await using var web = new WebHarness();
        var finance = Finance(web);
        var treasury = AddChild(web, "Treasury", finance);
        var client = await web.SignedInAsync(Hr);

        var response = await WebHarness.PostFormAsync(
            client, "/departments", $"/departments/{finance.Id}/update", new() { ["name"] = "Finance", ["parentId"] = treasury.Id.ToString() });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/departments?error=cycle", response.Headers.Location.OriginalString);
        Assert.Contains("under itself or under one of its descendants", page);
        Assert.Null(finance.ParentId);
    }

    [Fact]
    public async Task Renaming_to_the_name_of_a_sibling_is_refused()
    {
        await using var web = new WebHarness();
        var sales = Sales(web);
        var client = await web.SignedInAsync(Hr);

        var response = await WebHarness.PostFormAsync(
            client, "/departments", $"/departments/{sales.Id}/update", new() { ["name"] = "finance", ["parentId"] = "" });

        Assert.Equal("/departments?error=duplicate-name", response.Headers.Location!.OriginalString);
        Assert.Equal("Sales", sales.Name);
    }

    [Fact]
    public async Task A_department_that_is_not_there_is_reported_when_updating()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var response = await WebHarness.PostFormAsync(
            client, "/departments", $"/departments/{Guid.NewGuid()}/update", new() { ["name"] = "X", ["parentId"] = "" });

        Assert.Equal("/departments?error=not-found", response.Headers.Location!.OriginalString);
    }

    // ---- Delete with a confirmation

    [Fact]
    public async Task Asking_to_delete_shows_a_confirmation_with_the_name_and_deletes_nothing()
    {
        await using var web = new WebHarness();
        var sales = Sales(web);
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, $"/departments/{sales.Id}/delete");

        Assert.Contains("Sales", page);
        Assert.Contains("cannot be undone", page);
        Assert.Contains($"action=\"/departments/{sales.Id}/delete\"", page);
        Assert.Contains("href=\"/departments\"", page);
        Assert.Contains(web.State.Departments, d => d.Id == sales.Id);
    }

    [Fact]
    public async Task Confirming_deletes_the_department_and_the_tree_no_longer_shows_it()
    {
        await using var web = new WebHarness();
        var sales = Sales(web);
        var client = await web.SignedInAsync(Hr);

        var response = await WebHarness.PostFormAsync(client, $"/departments/{sales.Id}/delete", $"/departments/{sales.Id}/delete", []);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/departments?deleted=true", response.Headers.Location.OriginalString);
        Assert.Contains("The department was deleted.", page);
        Assert.DoesNotContain(web.State.Departments, d => d.Id == sales.Id);
    }

    [Fact]
    public async Task A_department_with_subdepartments_is_not_deleted_and_the_page_says_why()
    {
        await using var web = new WebHarness();
        var finance = Finance(web);
        AddChild(web, "Treasury", finance);
        var client = await web.SignedInAsync(Hr);

        var response = await WebHarness.PostFormAsync(client, $"/departments/{finance.Id}/delete", $"/departments/{finance.Id}/delete", []);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/departments?error=has-children", response.Headers.Location.OriginalString);
        Assert.Contains("subdepartments", page);
        Assert.Contains(web.State.Departments, d => d.Id == finance.Id);
    }

    [Fact]
    public async Task The_confirmation_of_a_department_that_is_not_there_says_so_and_offers_no_button()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, $"/departments/{Guid.NewGuid()}/delete");

        Assert.Contains("does not exist", page);
        Assert.DoesNotContain("name=\"__RequestVerificationToken\"", page);
    }

    // ---- Who sees it, the API down, language

    [Fact]
    public async Task Only_hr_has_the_departments_entry_in_the_menu()
    {
        await using var web = new WebHarness();
        var hr = await web.SignedInAsync(Hr);
        var admin = await web.SignedInAsync("admin@andina.example");
        var employee = await web.SignedInAsync("employee@andina.example");

        Assert.Contains("href=\"/departments\"", await WebHarness.GetAsync(hr, "/account"));
        Assert.DoesNotContain("href=\"/departments\"", await WebHarness.GetAsync(admin, "/account"));
        Assert.DoesNotContain("href=\"/departments\"", await WebHarness.GetAsync(employee, "/account"));
    }

    [Theory]
    [InlineData("admin@andina.example")]
    [InlineData("employee@andina.example")]
    [InlineData("platform@corehr.example")]
    public async Task Other_roles_cannot_use_the_page_or_the_actions_and_the_api_is_not_called(string email)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);
        var sales = Sales(web);
        var calls = web.State.Calls.Count;

        var page = await client.GetAsync("/departments");
        var confirmation = await client.GetAsync($"/departments/{sales.Id}/delete");
        var create = await client.PostAsync("/departments/create", new FormUrlEncodedContent(new Dictionary<string, string> { ["name"] = "X" }));
        var update = await client.PostAsync($"/departments/{sales.Id}/update", new FormUrlEncodedContent(new Dictionary<string, string> { ["name"] = "X" }));
        var delete = await client.PostAsync($"/departments/{sales.Id}/delete", new FormUrlEncodedContent([]));

        foreach (var response in new[] { page, confirmation, create, update, delete })
        {
            Assert.Equal("/not-found", response.Headers.Location!.OriginalString);
        }

        Assert.DoesNotContain(web.State.Calls.Skip(calls), call => call.Path.StartsWith("/departments", StringComparison.Ordinal));
        Assert.Contains(web.State.Departments, d => d.Id == sales.Id && d.Name == "Sales");
    }

    [Fact]
    public async Task With_the_api_down_the_page_and_the_actions_report_it()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);
        var sales = Sales(web);
        await WebHarness.GetAsync(client, "/departments");
        web.State.Unreachable = true;

        var unavailablePage = await WebHarness.GetAsync(client, "/departments");
        var create = await WebHarness.PostFormAsync(client, "/change-password", "/departments/create", new() { ["name"] = "X", ["parentId"] = "" });
        var delete = await WebHarness.PostFormAsync(client, "/change-password", $"/departments/{sales.Id}/delete", []);
        web.State.Unreachable = false;

        Assert.Contains("unavailable", unavailablePage, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("/departments?error=unavailable", create.Headers.Location!.OriginalString);
        Assert.StartsWith("/departments?error=unavailable", delete.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task The_texts_are_in_spanish_when_asked()
    {
        await using var web = new WebHarness();
        var sales = Sales(web);
        var client = await web.SignedInAsync(Hr, "es");

        var page = await WebHarness.GetAsync(client, "/departments");
        var confirmation = await WebHarness.GetAsync(client, $"/departments/{sales.Id}/delete");

        Assert.Contains("Departamentos", page);
        Assert.Contains("Eliminar", page);
        Assert.Contains("No se puede deshacer", confirmation);
    }
}

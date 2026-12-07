using System.Text.RegularExpressions;

namespace CoreHr.Web.Tests;

// The look itself is checked in a browser; these pin the markup the styles hang on.
public class DepartmentTreeLayoutTests
{
    private const string Hr = "hr@andina.example";

    [Fact]
    public async Task The_tree_has_a_title_and_one_row_per_department()
    {
        await using var web = new WebHarness();
        var finance = web.State.Departments.Single(d => d.Name == "Finance");
        web.State.Departments.Add(new FakeApiState.FakeDepartment("Treasury", finance.Id));
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/departments");

        Assert.Contains("Department tree", page);
        Assert.Equal(web.State.Departments.Count, Regex.Matches(page, "<form[^>]*class=\"department-row\"").Count);
    }

    [Fact]
    public async Task A_subdepartment_sits_in_a_list_nested_inside_its_parent()
    {
        await using var web = new WebHarness();
        var finance = web.State.Departments.Single(d => d.Name == "Finance");
        web.State.Departments.Add(new FakeApiState.FakeDepartment("Treasury", finance.Id));
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/departments");

        Assert.Matches(new Regex(@"<ul class=""department-tree"">.*?value=""Finance"".*?<ul>.*?value=""Treasury""", RegexOptions.Singleline), page);
    }

    [Fact]
    public async Task Without_departments_there_is_no_tree_and_no_title()
    {
        await using var web = new WebHarness();
        web.State.Departments.Clear();
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/departments");

        Assert.DoesNotContain("Department tree", page);
        Assert.DoesNotContain("department-tree", page);
    }

    [Fact]
    public async Task The_tree_title_is_in_spanish_when_asked()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr, "es");

        var page = await WebHarness.GetAsync(client, "/departments");

        Assert.Contains("Árbol de departamentos", page);
    }
}

using System.Text.RegularExpressions;
using CoreHr.Contracts.Employees;

namespace CoreHr.Web.Tests;

public class OrgChartPageTests
{
    private const string Employee = "employee@andina.example";

    private static OrgChartNodeResponse Node(string first, string last, string? position = "Analyst", Guid? manager = null, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), manager, first, last, position, HasPhoto: false);

    // Dora Boss (root) > Carlos Mid > Leo Leaf, and Ana Direct under Dora.
    private static (OrgChartNodeResponse Boss, OrgChartNodeResponse Mid, OrgChartNodeResponse Leaf, OrgChartNodeResponse Direct) Fill(WebHarness web)
    {
        var boss = Node("Dora", "Boss", "Director");
        var mid = Node("Carlos", "Mid", "Lead", boss.Id);
        var leaf = Node("Leo", "Gómez", "Engineer", mid.Id);
        var direct = Node("Ana", "Direct", "Analyst", boss.Id);
        web.State.OrgChart.AddRange([boss, mid, leaf, direct]);

        return (boss, mid, leaf, direct);
    }

    [Theory]
    [InlineData("en", "Org chart")]
    [InlineData("es", "Organigrama")]
    public async Task The_chart_shows_name_and_position_of_everyone_as_a_tree(string language, string title)
    {
        await using var web = new WebHarness();
        Fill(web);
        var client = await web.SignedInAsync(Employee, language);

        var page = await WebHarness.GetAsync(client, "/org-chart");

        Assert.Contains(title, page);
        foreach (var text in new[] { "Boss, Dora", "Director", "Mid, Carlos", "Lead", "Gómez, Leo", "Engineer", "Direct, Ana", "Analyst" })
        {
            Assert.Contains(text, page);
        }

        // Each person is inside the list of their boss: the boss opens first, then the mid manager, then their report.
        Assert.True(page.IndexOf("Boss, Dora") < page.IndexOf("Mid, Carlos") && page.IndexOf("Mid, Carlos") < page.IndexOf("Gómez, Leo"));
        Assert.Contains("<details", page);
        Assert.DoesNotContain("href=\"/employees", page);
    }

    [Fact]
    public async Task Only_the_roots_come_open()
    {
        await using var web = new WebHarness();
        Fill(web);
        var client = await web.SignedInAsync(Employee);

        var page = await WebHarness.GetAsync(client, "/org-chart");

        Assert.Single(Regex.Matches(page, "<details[^>]* open"));
        Assert.Equal(2, Regex.Matches(page, "<details").Count);
    }

    [Fact]
    public async Task Searching_opens_the_way_to_the_match_and_marks_it_without_regard_to_case_or_accents()
    {
        await using var web = new WebHarness();
        Fill(web);
        var client = await web.SignedInAsync(Employee);

        var page = await WebHarness.GetAsync(client, "/org-chart?q=GOMEZ");

        Assert.Equal(2, Regex.Matches(page, "<details[^>]* open").Count);
        Assert.Matches("<mark[^>]*>Gómez, Leo</mark>", page);
        Assert.Contains("value=\"GOMEZ\"", page);
        Assert.Contains("Matches: 1", page);
        Assert.DoesNotContain("<mark>Boss", page);
    }

    [Fact]
    public async Task Searching_leaves_out_the_branches_without_a_match()
    {
        await using var web = new WebHarness();
        Fill(web);
        web.State.OrgChart.Add(Node("Other", "Root", "Director"));
        var client = await web.SignedInAsync(Employee);

        var page = await WebHarness.GetAsync(client, "/org-chart?q=gomez");

        Assert.Contains("Boss, Dora", page);
        Assert.DoesNotContain("Root, Other", page);
    }

    [Fact]
    public async Task Without_a_search_every_branch_is_there()
    {
        await using var web = new WebHarness();
        Fill(web);
        web.State.OrgChart.Add(Node("Other", "Root", "Director"));
        var client = await web.SignedInAsync(Employee);

        var page = await WebHarness.GetAsync(client, "/org-chart");

        Assert.Contains("Root, Other", page);
    }

    [Theory]
    [InlineData("en", "Nobody matches “zzz”.")]
    [InlineData("es", "Nadie coincide con «zzz».")]
    public async Task A_search_nobody_matches_says_so(string language, string text)
    {
        await using var web = new WebHarness();
        Fill(web);
        var client = await web.SignedInAsync(Employee, language);

        var page = await WebHarness.GetAsync(client, "/org-chart?q=zzz");

        Assert.Contains(text, page);
        Assert.DoesNotContain("Boss, Dora", page);
    }

    [Fact]
    public async Task Someone_whose_boss_is_not_in_the_chart_is_a_root()
    {
        await using var web = new WebHarness();
        web.State.OrgChart.Add(Node("Orphan", "Lost", manager: Guid.NewGuid()));
        var client = await web.SignedInAsync(Employee);

        var page = await WebHarness.GetAsync(client, "/org-chart");

        Assert.Contains("Lost, Orphan", page);
    }

    [Fact]
    public async Task A_loop_in_the_data_does_not_hang_the_page_and_loses_nobody()
    {
        await using var web = new WebHarness();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        web.State.OrgChart.Add(Node("One", "Loop", manager: second, id: first));
        web.State.OrgChart.Add(Node("Two", "Loop", manager: first, id: second));
        var client = await web.SignedInAsync(Employee);

        var page = await WebHarness.GetAsync(client, "/org-chart");

        Assert.Contains("Loop, One", page);
        Assert.Contains("Loop, Two", page);
    }

    [Theory]
    [InlineData("en", "There is nobody in the company yet.")]
    [InlineData("es", "Todavía no hay nadie en la empresa.")]
    public async Task A_company_without_people_is_told_so(string language, string text)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Employee, language);

        var page = await WebHarness.GetAsync(client, "/org-chart");

        Assert.Contains(text, page);
    }

    [Theory]
    [InlineData("admin@andina.example")]
    [InlineData("hr@andina.example")]
    [InlineData("manager@andina.example")]
    [InlineData("employee@andina.example")]
    public async Task The_four_company_roles_have_the_page_and_the_menu_entry(string email)
    {
        await using var web = new WebHarness();
        Fill(web);
        var client = await web.SignedInAsync(email);

        var page = await WebHarness.GetAsync(client, "/org-chart");

        Assert.Contains("Boss, Dora", page);
        Assert.Contains("href=\"/org-chart\"", page);
    }

    [Fact]
    public async Task The_platform_admin_has_neither_the_page_nor_the_menu_entry()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync("platform@corehr.example");

        var response = await client.GetAsync("/org-chart");
        var account = await WebHarness.GetAsync(client, "/account");

        Assert.Equal("/not-found", response.Headers.Location!.PathAndQuery());
        Assert.DoesNotContain("href=\"/org-chart\"", account);
    }

    [Fact]
    public async Task Without_a_session_the_page_asks_to_sign_in()
    {
        await using var web = new WebHarness();

        var response = await web.CreateClient().GetAsync("/org-chart");

        Assert.StartsWith("/login", response.Headers.Location!.PathAndQuery());
    }
}

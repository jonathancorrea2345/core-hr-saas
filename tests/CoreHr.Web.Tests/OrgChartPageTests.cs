using System.Text.RegularExpressions;
using CoreHr.Contracts.Employees;

namespace CoreHr.Web.Tests;

public class OrgChartPageTests
{
    private const string Employee = "employee@andina.example";

    private static OrgChartNodeResponse Node(string first, string last, string? position = "Analyst", Guid? manager = null, Guid? id = null, bool hasPhoto = false) =>
        new(id ?? Guid.NewGuid(), manager, first, last, position, hasPhoto);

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

    [Fact]
    public async Task Each_person_is_a_card_and_the_drawing_scrolls_inside_its_own_frame()
    {
        await using var web = new WebHarness();
        Fill(web);
        var client = await web.SignedInAsync(Employee);

        var page = await WebHarness.GetAsync(client, "/org-chart");

        Assert.Equal(4, Regex.Matches(page, "class=\"org-card\"").Count);
        Assert.Matches("<div[^>]*class=\"org-scroll\"[^>]*>", page);
        Assert.Matches("<div[^>]*class=\"org-scroll\"[^>]*tabindex=\"0\"|<div[^>]*tabindex=\"0\"[^>]*class=\"org-scroll\"", page);
        Assert.Matches("<div[^>]*class=\"org-scroll\"[^>]*role=\"region\"|<div[^>]*role=\"region\"[^>]*class=\"org-scroll\"", page);
        Assert.Matches("<ul[^>]*class=\"org-tree\"", page);

        // A card with reports is the heading of its branch; the reports hang below it in their own list.
        Assert.Matches("<details[^>]*>\\s*<summary[^>]*class=\"org-card\"", page);
        Assert.Matches("</summary>\\s*<ul>", page);
    }

    [Fact]
    public async Task Without_a_photo_the_card_shows_the_initials_and_with_one_it_shows_the_photo()
    {
        await using var web = new WebHarness();
        var boss = Node("Dora", "Boss", "Director", hasPhoto: true);
        var report = Node("Ana", "Direct", "Analyst", boss.Id);
        web.State.OrgChart.AddRange([boss, report]);
        var client = await web.SignedInAsync(Employee);

        var page = await WebHarness.GetAsync(client, "/org-chart");

        Assert.Matches($"<img[^>]*class=\"avatar\"[^>]*src=\"/photos/{boss.Id}\"[^>]*loading=\"lazy\"|<img[^>]*src=\"/photos/{boss.Id}\"[^>]*class=\"avatar\"[^>]*loading=\"lazy\"", page);
        Assert.Single(Regex.Matches(page, "<img"));
        Assert.DoesNotContain(">DB</span>", page);
        Assert.Matches("<span[^>]*class=\"avatar\"[^>]*>AD</span>", page);
    }

    [Fact]
    public async Task Searching_hides_the_siblings_without_a_match_and_what_hangs_from_a_match()
    {
        await using var web = new WebHarness();
        Fill(web);
        var client = await web.SignedInAsync(Employee);

        var byLeaf = await WebHarness.GetAsync(client, "/org-chart?q=leo");
        var byMid = await WebHarness.GetAsync(client, "/org-chart?q=carlos");

        Assert.Contains("Mid, Carlos", byLeaf);
        Assert.Contains("Gómez, Leo", byLeaf);
        Assert.DoesNotContain("Direct, Ana", byLeaf);
        Assert.Contains("Boss, Dora", byMid);
        Assert.Contains("Mid, Carlos", byMid);
        Assert.DoesNotContain("Gómez, Leo", byMid);
        Assert.DoesNotContain("Direct, Ana", byMid);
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

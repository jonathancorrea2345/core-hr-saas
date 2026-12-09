using System.Net;
using CoreHr.Contracts.Employees;

namespace CoreHr.Web.Tests;

public class TeamPageTests
{
    private const string Manager = "manager@andina.example";

    private static TeamMemberResponse Member(string first, string last, string? manager = null) =>
        new(Guid.NewGuid(), first, last, $"{first.ToLowerInvariant()}@andina.example", "Analyst", "Sales", manager, new DateOnly(2026, 3, 1));

    private static async Task<string> BodyAsync(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    [Theory]
    [InlineData("en", "My team", "Work email", "Hire date")]
    [InlineData("es", "Mi equipo", "Correo laboral", "Fecha de ingreso")]
    public async Task The_manager_sees_the_working_data_of_the_team(string language, string title, string email, string hired)
    {
        await using var web = new WebHarness();
        web.State.Team.Add(Member("Ana", "Gómez", "Dora Boss"));
        web.State.Team.Add(Member("Dora", "Boss"));
        var client = await web.SignedInAsync(Manager, language);

        var page = await WebHarness.GetAsync(client, "/team");

        Assert.Contains(title, page);
        Assert.Contains(email, page);
        Assert.Contains(hired, page);
        Assert.Contains("Gómez, Ana", page);
        Assert.Contains("ana@andina.example", page);
        Assert.Contains("Analyst", page);
        Assert.Contains("Sales", page);
        Assert.Contains("Dora Boss", page);
        Assert.Contains("2026-03-01", page);
    }

    [Fact]
    public async Task The_page_shows_no_link_to_a_record_nor_personal_data()
    {
        await using var web = new WebHarness();
        web.State.Team.Add(Member("Ana", "Gómez"));
        var client = await web.SignedInAsync(Manager);

        var page = await WebHarness.GetAsync(client, "/team");

        Assert.DoesNotContain("/employees/", page);
        Assert.DoesNotContain("/edit", page);
    }

    [Fact]
    public async Task A_team_of_many_comes_in_pages()
    {
        await using var web = new WebHarness();
        for (var index = 0; index < 25; index++)
        {
            web.State.Team.Add(Member($"Member{index:00}", "Pedro"));
        }

        var client = await web.SignedInAsync(Manager);

        var first = await WebHarness.GetAsync(client, "/team");
        var second = await WebHarness.GetAsync(client, "/team?page=2");

        Assert.Contains("Page 1 of 2", first);
        Assert.Contains("href=\"/team?page=2\"", first);
        Assert.Contains("Pedro, Member24", second);
        Assert.DoesNotContain("Pedro, Member00", second);
        Assert.Contains("href=\"/team?page=1\"", second);
    }

    [Theory]
    [InlineData("en", "Nobody is in your team yet.")]
    [InlineData("es", "Todavía no hay nadie en tu equipo.")]
    public async Task A_manager_without_a_team_is_told_so(string language, string text)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Manager, language);

        var page = await WebHarness.GetAsync(client, "/team");

        Assert.Contains(text, page);
    }

    [Fact]
    public async Task A_page_that_is_not_a_number_is_the_first()
    {
        await using var web = new WebHarness();
        web.State.Team.Add(Member("Ana", "Gómez"));
        var client = await web.SignedInAsync(Manager);

        var page = await WebHarness.GetAsync(client, "/team?page=abc");

        Assert.Contains("Gómez, Ana", page);
    }

    [Theory]
    [InlineData("hr@andina.example")]
    [InlineData("employee@andina.example")]
    [InlineData("admin@andina.example")]
    [InlineData("platform@corehr.example")]
    public async Task Only_a_manager_has_the_page(string email)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);

        var response = await client.GetAsync("/team");

        Assert.Equal("/not-found", response.Headers.Location!.PathAndQuery());
    }

    [Fact]
    public async Task Without_a_session_the_page_asks_to_sign_in()
    {
        await using var web = new WebHarness();

        var response = await web.CreateClient().GetAsync("/team");

        Assert.StartsWith("/login", response.Headers.Location!.PathAndQuery());
    }

    [Theory]
    [InlineData("manager@andina.example", true, false, false)]
    [InlineData("hr@andina.example", false, true, true)]
    [InlineData("employee@andina.example", false, false, false)]
    public async Task The_menu_offers_each_role_only_its_own_screens(string email, bool team, bool employees, bool departments)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);

        var page = await WebHarness.GetAsync(client, "/account");

        Assert.Equal(team, page.Contains("href=\"/team\""));
        Assert.Equal(employees, page.Contains("href=\"/employees\""));
        Assert.Equal(departments, page.Contains("href=\"/departments\""));
        Assert.False(page.Contains("href=\"/users\"") || page.Contains("href=\"/company\""));
    }
}

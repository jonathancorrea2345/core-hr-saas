using System.Text.RegularExpressions;

namespace CoreHr.Web.Tests;

// The stacking itself is checked in a browser; these pin the labels the narrow layout shows.
public class NarrowTableTests
{
    [Fact]
    public async Task Each_cell_of_the_users_table_carries_the_name_of_its_column()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync("admin@andina.example");

        var page = await WebHarness.GetAsync(client, "/users");

        Assert.Matches(new Regex(@"<td role=""cell"" data-label=""Email"">maria@andina\.example</td>"), page);
        Assert.Contains("<td role=\"cell\" data-label=\"Role\">", page);
        Assert.Contains("<td role=\"cell\" data-label=\"Status\">", page);
    }

    [Fact]
    public async Task Each_cell_of_the_companies_table_carries_the_name_of_its_column()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync("platform@corehr.example");

        var page = await WebHarness.GetAsync(client, "/companies");

        Assert.Contains("<td role=\"cell\" data-label=\"Identifier\">", page);
        Assert.Contains("<td role=\"cell\" data-label=\"Name\">", page);
        Assert.Contains("<td role=\"cell\" data-label=\"Status\">", page);
    }

    [Fact]
    public async Task The_labels_follow_the_language_of_the_page()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync("admin@andina.example", "es");

        var page = await WebHarness.GetAsync(client, "/users");

        Assert.Contains("<td role=\"cell\" data-label=\"Correo electrónico\">", page);
    }

    [Theory]
    [InlineData("admin@andina.example", "/users")]
    [InlineData("platform@corehr.example", "/companies")]
    public async Task The_table_keeps_its_roles_when_the_narrow_layout_stacks_it(string email, string path)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);

        var page = await WebHarness.GetAsync(client, path);

        Assert.Contains("<table class=\"data-table\" role=\"table\">", page);
        Assert.Contains("<tr role=\"row\">", page);
        Assert.Contains("<th role=\"columnheader\">", page);
        Assert.Contains("role=\"cell\"", page);
    }
}

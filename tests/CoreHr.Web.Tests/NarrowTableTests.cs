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

        Assert.Matches(new Regex(@"<td data-label=""Email"">maria@andina\.example</td>"), page);
        Assert.Contains("<td data-label=\"Role\">", page);
        Assert.Contains("<td data-label=\"Status\">", page);
    }

    [Fact]
    public async Task Each_cell_of_the_companies_table_carries_the_name_of_its_column()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync("platform@corehr.example");

        var page = await WebHarness.GetAsync(client, "/companies");

        Assert.Contains("<td data-label=\"Identifier\">", page);
        Assert.Contains("<td data-label=\"Name\">", page);
        Assert.Contains("<td data-label=\"Status\">", page);
    }

    [Fact]
    public async Task The_labels_follow_the_language_of_the_page()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync("admin@andina.example", "es");

        var page = await WebHarness.GetAsync(client, "/users");

        Assert.Contains("<td data-label=\"Correo electrónico\">", page);
    }
}

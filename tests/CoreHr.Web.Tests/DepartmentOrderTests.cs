namespace CoreHr.Web.Tests;

/// <summary>The API decides the order of the departments, which knows how accented names sort.</summary>
public class DepartmentOrderTests
{
    [Fact]
    public async Task The_tree_keeps_the_order_of_the_api()
    {
        await using var web = new WebHarness();
        web.State.Departments.Clear();
        web.State.Departments.Add(new("Álvarez", null));
        web.State.Departments.Add(new("Zapata", null));
        var client = await web.SignedInAsync("hr@andina.example", "es");

        var html = System.Net.WebUtility.HtmlDecode(await WebHarness.GetAsync(client, "/departments"));

        Assert.True(html.IndexOf("value=\"Álvarez\"", StringComparison.Ordinal) >= 0);
        Assert.True(
            html.IndexOf("value=\"Álvarez\"", StringComparison.Ordinal) < html.IndexOf("value=\"Zapata\"", StringComparison.Ordinal));
    }
}

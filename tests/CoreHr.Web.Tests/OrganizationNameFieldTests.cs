namespace CoreHr.Web.Tests;

/// <summary>What the department and position screens say about names, and what they leave to the API.</summary>
public class OrganizationNameFieldTests
{
    private const string Hr = "hr@andina.example";

    [Theory]
    [InlineData("/positions")]
    [InlineData("/departments")]
    public async Task A_rejected_name_mentions_control_characters(string path)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, $"{path}?error=invalid-name");

        Assert.Contains("control characters", page);
    }

    // The limit applies to the composed name, so the browser must not cut what is typed or pasted.
    [Theory]
    [InlineData("/positions")]
    [InlineData("/departments")]
    public async Task The_browser_does_not_cut_names(string path)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, path);

        Assert.DoesNotContain("maxlength", page);
    }

    [Fact]
    public async Task A_position_row_names_its_column_for_narrow_screens()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/positions");

        Assert.Matches("<td role=\"cell\" class=\"stacked\" data-label=\"Name\">", page);
    }
}

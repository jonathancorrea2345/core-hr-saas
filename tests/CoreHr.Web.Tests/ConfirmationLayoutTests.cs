using System.Text.RegularExpressions;

namespace CoreHr.Web.Tests;

// The look itself is checked in a browser; these pin the markup the styles hang on.
public class ConfirmationLayoutTests
{
    [Fact]
    public async Task The_button_that_deactivates_an_account_has_the_warning_style()
    {
        await using var web = new WebHarness();
        var maria = web.State.Users.Single(u => u.Email == "maria@andina.example");
        var client = await web.SignedInAsync("admin@andina.example");

        var page = await WebHarness.GetAsync(client, $"/users/{maria.Id}/deactivate");

        Assert.Matches(new Regex(@"<button[^>]*class=""danger""[^>]*>Yes, deactivate"), page);
    }

    [Fact]
    public async Task The_button_that_deletes_a_department_has_the_warning_style()
    {
        await using var web = new WebHarness();
        var sales = web.State.Departments.Single(d => d.Name == "Sales");
        var client = await web.SignedInAsync("hr@andina.example");

        var page = await WebHarness.GetAsync(client, $"/departments/{sales.Id}/delete");

        Assert.Matches(new Regex(@"<button[^>]*class=""danger""[^>]*>Yes, delete"), page);
    }

    [Fact]
    public async Task The_not_found_page_is_a_card_with_a_way_back_to_the_start()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync("admin@andina.example");

        var page = await WebHarness.GetAsync(client, "/not-found");

        Assert.Contains("mud-paper", page);
        Assert.Matches(new Regex(@"<a href=""/"">Back to home</a>"), page);
    }

    [Fact]
    public async Task The_not_found_page_offers_the_way_back_in_spanish_when_asked()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync("admin@andina.example", "es");

        var page = await WebHarness.GetAsync(client, "/not-found");

        Assert.Contains(">Volver al inicio</a>", page);
    }
}

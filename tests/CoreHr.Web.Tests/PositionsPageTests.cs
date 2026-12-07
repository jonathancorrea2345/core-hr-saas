using System.Text.RegularExpressions;

namespace CoreHr.Web.Tests;

public class PositionsPageTests
{
    private const string Hr = "hr@andina.example";

    private static FakeApiState.FakePosition Accountant(WebHarness web) => web.State.Positions.Single(p => p.Name == "Accountant");

    // ---- The list

    [Fact]
    public async Task HR_sees_each_position_with_its_rename_form_and_delete_link()
    {
        await using var web = new WebHarness();
        var accountant = Accountant(web);
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/positions");

        Assert.Matches(new Regex(@"<div class=""table-scroll"">\s*<table class=""data-table"" role=""table"">"), page);
        Assert.Matches(new Regex($"<form[^>]*action=\"/positions/{accountant.Id}/rename\".*?value=\"Accountant\"", RegexOptions.Singleline), page);
        Assert.Contains($"href=\"/positions/{accountant.Id}/delete\"", page);
        Assert.Contains("action=\"/positions/create\"", page);
        Assert.Contains("Seller", page);
    }

    // ---- Create and rename

    [Fact]
    public async Task Creating_a_position_confirms_it_and_the_list_shows_it()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var response = await WebHarness.PostFormAsync(client, "/positions", "/positions/create", new() { ["name"] = "Lawyer" });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/positions?created=true", response.Headers.Location.OriginalString);
        Assert.Contains("The position was created.", page);
        Assert.Contains("Lawyer", page);
    }

    [Fact]
    public async Task Renaming_a_position_confirms_it()
    {
        await using var web = new WebHarness();
        var accountant = Accountant(web);
        var client = await web.SignedInAsync(Hr);

        var response = await WebHarness.PostFormAsync(
            client, "/positions", $"/positions/{accountant.Id}/rename", new() { ["name"] = "Controller" });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/positions?renamed=true", response.Headers.Location.OriginalString);
        Assert.Contains("The position was renamed.", page);
        Assert.Equal("Controller", accountant.Name);
    }

    // ---- What the API refuses

    [Theory]
    [InlineData("seller", "duplicate-name", "already exists")]
    [InlineData("  ", "invalid-name", "at most 100")]
    public async Task A_refused_creation_or_rename_explains_why_and_changes_nothing(string name, string code, string text)
    {
        await using var web = new WebHarness();
        var accountant = Accountant(web);
        var client = await web.SignedInAsync(Hr);

        var create = await WebHarness.PostFormAsync(client, "/positions", "/positions/create", new() { ["name"] = name });
        var rename = await WebHarness.PostFormAsync(client, "/positions", $"/positions/{accountant.Id}/rename", new() { ["name"] = name });
        var page = await WebHarness.GetAsync(client, create.Headers.Location!.OriginalString);

        Assert.Equal($"/positions?error={code}", create.Headers.Location.OriginalString);
        Assert.Equal($"/positions?error={code}", rename.Headers.Location!.OriginalString);
        Assert.Contains(text, page);
        Assert.Equal(2, web.State.Positions.Count);
        Assert.Equal("Accountant", accountant.Name);
    }

    [Fact]
    public async Task A_position_that_is_not_there_is_reported()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var response = await WebHarness.PostFormAsync(client, "/positions", $"/positions/{Guid.NewGuid()}/rename", new() { ["name"] = "X" });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/positions?error=not-found", response.Headers.Location.OriginalString);
        Assert.Contains("The position does not exist.", page);
    }

    // ---- Delete with a confirmation

    [Fact]
    public async Task Asking_to_delete_shows_a_confirmation_and_only_its_button_deletes()
    {
        await using var web = new WebHarness();
        var accountant = Accountant(web);
        var client = await web.SignedInAsync(Hr);
        var path = $"/positions/{accountant.Id}/delete";

        var confirmation = await WebHarness.GetAsync(client, path);
        var stillThere = web.State.Positions.Contains(accountant);
        var response = await WebHarness.PostFormAsync(client, path, path, []);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Contains("Accountant", confirmation);
        Assert.Contains("cannot be undone", confirmation);
        Assert.Matches(new Regex(@"<button[^>]*class=""danger""[^>]*>Yes, delete"), confirmation);
        Assert.Contains("href=\"/positions\"", confirmation);
        Assert.True(stillThere);
        Assert.Equal("/positions?deleted=true", response.Headers.Location.OriginalString);
        Assert.Contains("The position was deleted.", page);
        Assert.DoesNotContain(accountant, web.State.Positions);
    }

    [Fact]
    public async Task The_confirmation_of_a_position_that_is_not_there_says_so_and_offers_no_button()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, $"/positions/{Guid.NewGuid()}/delete");

        Assert.Contains("The position does not exist.", page);
        Assert.DoesNotContain("name=\"__RequestVerificationToken\"", page);
    }

    // ---- Who sees it, the API down, language

    [Fact]
    public async Task Only_hr_has_the_positions_entry_in_the_menu()
    {
        await using var web = new WebHarness();
        var hr = await web.SignedInAsync(Hr);
        var admin = await web.SignedInAsync("admin@andina.example");

        Assert.Contains("href=\"/positions\"", await WebHarness.GetAsync(hr, "/account"));
        Assert.DoesNotContain("href=\"/positions\"", await WebHarness.GetAsync(admin, "/account"));
    }

    [Theory]
    [InlineData("admin@andina.example")]
    [InlineData("employee@andina.example")]
    [InlineData("platform@corehr.example")]
    public async Task Other_roles_cannot_use_the_page_or_the_actions_and_the_api_is_not_called(string email)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);
        var accountant = Accountant(web);
        var calls = web.State.Calls.Count;
        var form = () => new FormUrlEncodedContent(new Dictionary<string, string> { ["name"] = "X" });

        var page = await client.GetAsync("/positions");
        var confirmation = await client.GetAsync($"/positions/{accountant.Id}/delete");
        var create = await client.PostAsync("/positions/create", form());
        var rename = await client.PostAsync($"/positions/{accountant.Id}/rename", form());
        var delete = await client.PostAsync($"/positions/{accountant.Id}/delete", form());

        foreach (var response in new[] { page, confirmation, create, rename, delete })
        {
            Assert.Equal("/not-found", response.Headers.Location!.OriginalString);
        }

        Assert.DoesNotContain(web.State.Calls.Skip(calls), call => call.Path.StartsWith("/positions", StringComparison.Ordinal));
        Assert.Equal("Accountant", accountant.Name);
    }

    [Fact]
    public async Task With_the_api_down_the_page_and_the_actions_report_it()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);
        var accountant = Accountant(web);
        await WebHarness.GetAsync(client, "/positions");
        web.State.Unreachable = true;

        var page = await WebHarness.GetAsync(client, "/positions");
        var create = await WebHarness.PostFormAsync(client, "/change-password", "/positions/create", new() { ["name"] = "X" });
        var delete = await WebHarness.PostFormAsync(client, "/change-password", $"/positions/{accountant.Id}/delete", []);

        Assert.Contains("unavailable", page, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("/positions?error=unavailable", create.Headers.Location!.OriginalString);
        Assert.Equal("/positions?error=unavailable", delete.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task The_texts_are_in_spanish_when_asked()
    {
        await using var web = new WebHarness();
        var accountant = Accountant(web);
        var client = await web.SignedInAsync(Hr, "es");

        var page = await WebHarness.GetAsync(client, "/positions");
        var confirmation = await WebHarness.GetAsync(client, $"/positions/{accountant.Id}/delete");

        Assert.Contains("Cargos", page);
        Assert.Contains("Nuevo cargo", page);
        Assert.Contains("No se puede deshacer", confirmation);
    }
}

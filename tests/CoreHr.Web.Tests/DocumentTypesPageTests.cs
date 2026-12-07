using System.Text.RegularExpressions;

namespace CoreHr.Web.Tests;

public class DocumentTypesPageTests
{
    private const string Admin = "admin@andina.example";
    private const string Page = "/company/document-types";

    private static FakeApiState.FakeDocumentType Passport(WebHarness web) => web.State.DocumentTypes.Single(t => t.Name == "Passport");

    [Fact]
    public async Task The_company_admin_reaches_the_types_from_the_company_settings()
    {
        await using var web = new WebHarness();
        var passport = Passport(web);
        var client = await web.SignedInAsync(Admin);

        var settings = await WebHarness.GetAsync(client, "/company");
        var page = await WebHarness.GetAsync(client, Page);

        Assert.Contains($"href=\"{Page}\"", settings);
        Assert.Matches(new Regex(@"<div class=""table-scroll"">\s*<table class=""data-table"" role=""table"">"), page);
        Assert.Matches(new Regex($"<form[^>]*action=\"{Page}/{passport.Id}/rename\".*?value=\"Passport\"", RegexOptions.Singleline), page);
        Assert.Contains($"href=\"{Page}/{passport.Id}/delete\"", page);
        Assert.Contains($"action=\"{Page}/create\"", page);
        Assert.Contains("href=\"/company\"", page);
        Assert.Contains("National ID", page);
        Assert.Contains("wide-card", page);
    }

    [Fact]
    public async Task Creating_a_type_confirms_it_and_the_list_shows_it()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);

        var response = await WebHarness.PostFormAsync(client, Page, $"{Page}/create", new() { ["name"] = "Driver licence" });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal($"{Page}?created=true", response.Headers.Location.OriginalString);
        Assert.Contains("The document type was created.", page);
        Assert.Contains("Driver licence", page);
    }

    [Fact]
    public async Task Renaming_a_type_confirms_it()
    {
        await using var web = new WebHarness();
        var passport = Passport(web);
        var client = await web.SignedInAsync(Admin);

        var response = await WebHarness.PostFormAsync(client, Page, $"{Page}/{passport.Id}/rename", new() { ["name"] = "Travel passport" });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal($"{Page}?renamed=true", response.Headers.Location.OriginalString);
        Assert.Contains("The document type was renamed.", page);
        Assert.Equal("Travel passport", passport.Name);
    }

    [Theory]
    [InlineData("national id", "duplicate-name", "already exists")]
    [InlineData("  ", "invalid-name", "at most 100")]
    public async Task A_refused_creation_or_rename_explains_why_and_changes_nothing(string name, string code, string text)
    {
        await using var web = new WebHarness();
        var passport = Passport(web);
        var client = await web.SignedInAsync(Admin);

        var create = await WebHarness.PostFormAsync(client, Page, $"{Page}/create", new() { ["name"] = name });
        var rename = await WebHarness.PostFormAsync(client, Page, $"{Page}/{passport.Id}/rename", new() { ["name"] = name });
        var page = await WebHarness.GetAsync(client, create.Headers.Location!.OriginalString);

        Assert.Equal($"{Page}?error={code}", create.Headers.Location.OriginalString);
        Assert.Equal($"{Page}?error={code}", rename.Headers.Location!.OriginalString);
        Assert.Contains(text, page);
        Assert.Equal(2, web.State.DocumentTypes.Count);
        Assert.Equal("Passport", passport.Name);
    }

    [Fact]
    public async Task Asking_to_delete_shows_a_confirmation_and_only_its_button_deletes()
    {
        await using var web = new WebHarness();
        var passport = Passport(web);
        var client = await web.SignedInAsync(Admin);
        var path = $"{Page}/{passport.Id}/delete";

        var confirmation = await WebHarness.GetAsync(client, path);
        var stillThere = web.State.DocumentTypes.Contains(passport);
        var response = await WebHarness.PostFormAsync(client, path, path, []);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Contains("Passport", confirmation);
        Assert.Contains("cannot be undone", confirmation);
        Assert.Matches(new Regex(@"<button[^>]*class=""danger""[^>]*>Yes, delete"), confirmation);
        Assert.Contains($"href=\"{Page}\"", confirmation);
        Assert.True(stillThere);
        Assert.Equal($"{Page}?deleted=true", response.Headers.Location.OriginalString);
        Assert.Contains("The document type was deleted.", page);
        Assert.DoesNotContain(passport, web.State.DocumentTypes);
    }

    [Fact]
    public async Task A_type_that_is_not_there_is_reported()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        var missing = Guid.NewGuid();

        var response = await WebHarness.PostFormAsync(client, Page, $"{Page}/{missing}/rename", new() { ["name"] = "X" });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);
        var confirmation = await WebHarness.GetAsync(client, $"{Page}/{missing}/delete");

        Assert.Equal($"{Page}?error=not-found", response.Headers.Location.OriginalString);
        Assert.Contains("The document type does not exist.", page);
        Assert.Contains("The document type does not exist.", confirmation);
        Assert.DoesNotContain("name=\"__RequestVerificationToken\"", confirmation);
    }

    [Theory]
    [InlineData("hr@andina.example")]
    [InlineData("employee@andina.example")]
    [InlineData("platform@corehr.example")]
    public async Task Other_roles_cannot_use_the_page_or_the_actions_and_the_api_is_not_called(string email)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);
        var passport = Passport(web);
        var calls = web.State.Calls.Count;
        var form = () => new FormUrlEncodedContent(new Dictionary<string, string> { ["name"] = "X" });

        var page = await client.GetAsync(Page);
        var confirmation = await client.GetAsync($"{Page}/{passport.Id}/delete");
        var create = await client.PostAsync($"{Page}/create", form());
        var rename = await client.PostAsync($"{Page}/{passport.Id}/rename", form());
        var delete = await client.PostAsync($"{Page}/{passport.Id}/delete", form());

        foreach (var response in new[] { page, confirmation, create, rename, delete })
        {
            Assert.Equal("/not-found", response.Headers.Location!.OriginalString);
        }

        Assert.DoesNotContain(web.State.Calls.Skip(calls), call => call.Path.StartsWith("/identity-document-types", StringComparison.Ordinal));
        Assert.Equal("Passport", passport.Name);
    }

    [Fact]
    public async Task With_the_api_down_the_page_and_the_actions_report_it()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        var passport = Passport(web);
        await WebHarness.GetAsync(client, Page);
        web.State.Unreachable = true;

        var page = await WebHarness.GetAsync(client, Page);
        var create = await WebHarness.PostFormAsync(client, "/change-password", $"{Page}/create", new() { ["name"] = "X" });
        var delete = await WebHarness.PostFormAsync(client, "/change-password", $"{Page}/{passport.Id}/delete", []);

        Assert.Contains("unavailable", page, StringComparison.OrdinalIgnoreCase);
        Assert.Equal($"{Page}?error=unavailable", create.Headers.Location!.OriginalString);
        Assert.Equal($"{Page}?error=unavailable", delete.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task The_texts_are_in_spanish_when_asked()
    {
        await using var web = new WebHarness();
        var passport = Passport(web);
        var client = await web.SignedInAsync(Admin, "es");

        var page = await WebHarness.GetAsync(client, Page);
        var confirmation = await WebHarness.GetAsync(client, $"{Page}/{passport.Id}/delete");

        Assert.Contains("Tipos de documento", page);
        Assert.Contains("Nuevo tipo", page);
        Assert.Contains("No se puede deshacer", confirmation);
    }
}

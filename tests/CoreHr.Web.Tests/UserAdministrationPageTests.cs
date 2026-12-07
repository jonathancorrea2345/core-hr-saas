using System.Net;

namespace CoreHr.Web.Tests;

public class UserAdministrationPageTests
{
    private const string Admin = "admin@andina.example";

    private static FakeApiState.FakeUser Maria(WebHarness web) => web.State.Users.Single(user => user.Email == "maria@andina.example");

    // ---- The list offers the actions

    [Fact]
    public async Task Each_account_that_is_not_deactivated_offers_a_role_change_and_deactivating()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        var maria = Maria(web);

        var page = await WebHarness.GetAsync(client, "/users");

        Assert.Contains($"action=\"/users/{maria.Id}/role\"", page);
        Assert.Contains($"href=\"/users/{maria.Id}/deactivate\"", page);
    }

    [Fact]
    public async Task A_deactivated_account_is_shown_as_such_without_any_action()
    {
        await using var web = new WebHarness();
        var maria = Maria(web);
        maria.Status = "Deactivated";
        var client = await web.SignedInAsync(Admin);

        var page = await WebHarness.GetAsync(client, "/users");

        Assert.Contains("Deactivated", page);
        Assert.DoesNotContain($"action=\"/users/{maria.Id}/role\"", page);
        Assert.DoesNotContain($"/users/{maria.Id}/deactivate", page);
        Assert.DoesNotContain($"/users/{maria.Id}/resend", page);
    }

    // ---- Changing a role

    [Fact]
    public async Task Changing_a_role_confirms_it_and_the_list_shows_the_new_role()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        var maria = Maria(web);

        var response = await WebHarness.PostFormAsync(client, "/users", $"/users/{maria.Id}/role", new() { ["role"] = "Manager" });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/users?roleChanged=true", response.Headers.Location.OriginalString);
        Assert.Contains("The role was changed.", page);
        Assert.Equal([(maria.Id, "Manager")], web.State.RoleChanges);
        Assert.Equal("Manager", maria.Role);
    }

    [Fact]
    public async Task A_role_the_api_refuses_is_reported_and_nothing_changes()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        var maria = Maria(web);

        var response = await WebHarness.PostFormAsync(client, "/users", $"/users/{maria.Id}/role", new() { ["role"] = "PlatformAdmin" });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/users?error=role-rejected", response.Headers.Location.OriginalString);
        Assert.Contains("could not be changed", page);
        Assert.Equal("Hr", maria.Role);
    }

    [Fact]
    public async Task The_last_active_company_admin_cannot_lose_the_role_and_the_page_says_why()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        var admin = web.State.Users.Single(user => user.Email == Admin);

        var response = await WebHarness.PostFormAsync(client, "/users", $"/users/{admin.Id}/role", new() { ["role"] = "Hr" });
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/users?error=last-admin", response.Headers.Location.OriginalString);
        Assert.Contains("at least one active Company Admin", page);
        Assert.Equal("CompanyAdmin", admin.Role);
    }

    // ---- Deactivating, with a confirmation

    [Fact]
    public async Task Asking_to_deactivate_shows_a_confirmation_with_the_email_and_the_warning_and_changes_nothing()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        var maria = Maria(web);

        var page = await WebHarness.GetAsync(client, $"/users/{maria.Id}/deactivate");

        Assert.Contains("maria@andina.example", page);
        Assert.Contains("cannot be undone", page);
        Assert.Contains($"action=\"/users/{maria.Id}/deactivate\"", page);
        Assert.Contains("href=\"/users\"", page);
        Assert.Empty(web.State.Deactivations);
        Assert.Equal("Active", maria.Status);
    }

    [Fact]
    public async Task Confirming_deactivates_the_account_and_the_list_shows_it_deactivated()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        var maria = Maria(web);

        var response = await WebHarness.PostFormAsync(client, $"/users/{maria.Id}/deactivate", $"/users/{maria.Id}/deactivate", []);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/users?deactivated=true", response.Headers.Location.OriginalString);
        Assert.Contains("The account was deactivated.", page);
        Assert.Equal([maria.Id], web.State.Deactivations);
        Assert.Equal("Deactivated", maria.Status);
    }

    [Fact]
    public async Task The_last_active_company_admin_cannot_be_deactivated_and_the_page_says_why()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        var admin = web.State.Users.Single(user => user.Email == Admin);

        var response = await WebHarness.PostFormAsync(client, $"/users/{admin.Id}/deactivate", $"/users/{admin.Id}/deactivate", []);
        var page = await WebHarness.GetAsync(client, response.Headers.Location!.OriginalString);

        Assert.Equal("/users?error=last-admin", response.Headers.Location.OriginalString);
        Assert.Contains("at least one active Company Admin", page);
        Assert.Empty(web.State.Deactivations);
    }

    [Fact]
    public async Task An_account_that_is_not_there_or_already_deactivated_is_reported()
    {
        await using var web = new WebHarness();
        var maria = Maria(web);
        maria.Status = "Deactivated";
        var client = await web.SignedInAsync(Admin);

        var confirmation = await WebHarness.GetAsync(client, $"/users/{maria.Id}/deactivate");
        var missing = await WebHarness.GetAsync(client, $"/users/{Guid.NewGuid()}/deactivate");
        var already = await WebHarness.PostFormAsync(client, "/users", $"/users/{maria.Id}/deactivate", []);
        var gone = await WebHarness.PostFormAsync(client, "/users", $"/users/{Guid.NewGuid()}/deactivate", []);

        Assert.DoesNotContain("name=\"__RequestVerificationToken\"", missing);
        Assert.Contains("does not exist", missing);
        Assert.Contains("does not exist", confirmation);
        Assert.Equal("/users?error=deactivated", already.Headers.Location!.OriginalString);
        Assert.Equal("/users?error=not-found", gone.Headers.Location!.OriginalString);
        Assert.Empty(web.State.Deactivations);
    }

    // ---- Acting on one's own account

    [Fact]
    public async Task When_an_admin_deactivates_themselves_with_another_admin_left_their_session_ends()
    {
        await using var web = new WebHarness();
        web.State.Users.Add(new("second@andina.example", "CompanyAdmin", "Active"));
        var client = await web.SignedInAsync(Admin);
        var admin = web.State.Users.Single(user => user.Email == Admin);

        var response = await WebHarness.PostFormAsync(client, $"/users/{admin.Id}/deactivate", $"/users/{admin.Id}/deactivate", []);
        var next = await client.GetAsync("/users");

        Assert.Equal("/users?deactivated=true", response.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, next.StatusCode);
        Assert.Contains("session-ended", next.Headers.Location!.OriginalString);
    }

    // ---- Who can use it, and the API failing

    [Theory]
    [InlineData("platform@corehr.example")]
    [InlineData("employee@andina.example")]
    public async Task Other_roles_cannot_use_the_confirmation_or_the_actions_and_the_api_is_not_called(string email)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);
        var maria = Maria(web);
        var calls = web.State.Calls.Count;

        var confirmation = await client.GetAsync($"/users/{maria.Id}/deactivate");
        var role = await client.PostAsync($"/users/{maria.Id}/role", new FormUrlEncodedContent(new Dictionary<string, string> { ["role"] = "Manager" }));
        var deactivate = await client.PostAsync($"/users/{maria.Id}/deactivate", new FormUrlEncodedContent([]));

        Assert.Equal("/not-found", confirmation.Headers.Location!.OriginalString);
        Assert.Equal("/not-found", role.Headers.Location!.OriginalString);
        Assert.Equal("/not-found", deactivate.Headers.Location!.OriginalString);
        Assert.DoesNotContain(web.State.Calls.Skip(calls), call => call.Path.StartsWith("/users", StringComparison.Ordinal));
        Assert.Empty(web.State.RoleChanges);
        Assert.Empty(web.State.Deactivations);
    }

    [Fact]
    public async Task With_the_api_down_the_actions_report_it_as_unavailable()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin);
        var maria = Maria(web);
        await WebHarness.GetAsync(client, "/users");
        web.State.Unreachable = true;

        var role = await WebHarness.PostFormAsync(client, "/change-password", $"/users/{maria.Id}/role", new() { ["role"] = "Manager" });
        var deactivate = await WebHarness.PostFormAsync(client, "/change-password", $"/users/{maria.Id}/deactivate", []);
        web.State.Unreachable = false;

        Assert.StartsWith("/users?error=unavailable", role.Headers.Location!.OriginalString);
        Assert.StartsWith("/users?error=unavailable", deactivate.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task The_texts_are_in_spanish_when_asked()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Admin, "es");
        var maria = Maria(web);

        var list = await WebHarness.GetAsync(client, "/users");
        var confirmation = await WebHarness.GetAsync(client, $"/users/{maria.Id}/deactivate");

        Assert.Contains("Desactivar", list);
        Assert.Contains("Cambiar", list);
        Assert.Contains("No se puede deshacer", confirmation);
    }
}

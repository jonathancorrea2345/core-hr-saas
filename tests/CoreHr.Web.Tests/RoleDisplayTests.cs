namespace CoreHr.Web.Tests;

public class RoleDisplayTests
{
    [Fact]
    public async Task The_users_table_shows_each_role_with_its_english_name()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync("admin@andina.example", "en");

        var page = await WebHarness.GetAsync(client, "/users");

        Assert.Contains("<td>Company Admin</td>", page);
        Assert.Contains("<td>HR</td>", page);
        Assert.Contains("<td>Employee</td>", page);
        Assert.DoesNotContain("<td>CompanyAdmin</td>", page);
        Assert.DoesNotContain("<td>Hr</td>", page);
    }

    [Fact]
    public async Task The_users_table_shows_each_role_with_its_spanish_name()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync("admin@andina.example", "es");

        var page = await WebHarness.GetAsync(client, "/users");

        Assert.Contains("<td>Administrador de empresa</td>", page);
        Assert.Contains("<td>RR. HH.</td>", page);
        Assert.Contains("<td>Empleado</td>", page);
    }

    [Fact]
    public async Task A_role_the_page_does_not_know_is_shown_as_it_comes()
    {
        await using var web = new WebHarness();
        web.State.Users.Add(new FakeApiState.FakeUser("odd@andina.example", "Auditor", "Active"));
        var client = await web.SignedInAsync("admin@andina.example", "en");

        var page = await WebHarness.GetAsync(client, "/users");

        Assert.Contains("<td>Auditor</td>", page);
    }

    [Theory]
    [InlineData("platform@corehr.example", "en", "Platform Admin", "PlatformAdmin")]
    [InlineData("platform@corehr.example", "es", "Administrador de la plataforma", "PlatformAdmin")]
    [InlineData("admin@andina.example", "es", "Administrador de empresa", "CompanyAdmin")]
    [InlineData("hr@andina.example", "en", "HR", ">Hr<")]
    public async Task The_account_page_shows_the_role_with_its_translated_name(string email, string language, string shown, string notShown)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email, language);

        var page = await WebHarness.GetAsync(client, "/account");

        Assert.Contains($"<dd>{shown}</dd>", page);
        Assert.DoesNotContain(notShown, page);
    }
}

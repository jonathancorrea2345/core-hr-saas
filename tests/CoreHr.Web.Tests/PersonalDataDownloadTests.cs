using System.Net;

namespace CoreHr.Web.Tests;

public class PersonalDataDownloadTests
{
    private const string Hr = "hr@andina.example";
    private const string Employee = "employee@andina.example";
    private const string Manager = "manager@andina.example";
    private const string Admin = "admin@andina.example";
    private const string Platform = "platform@corehr.example";
    private const string Own = "/me/data-export";

    [Theory]
    [InlineData("en", "Download personal data")]
    [InlineData("es", "Descargar datos personales")]
    public async Task The_record_of_an_employee_offers_the_download(string language, string text)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr, language);
        var id = web.State.Employees[0].Id;

        var page = await WebHarness.GetAsync(client, $"/employees/{id}/edit");

        Assert.Matches($"<a[^>]*href=\"/employees/{id}/data-export\"[^>]*>{text}</a>", page);
    }

    [Fact]
    public async Task The_record_of_who_left_offers_it_too()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);
        web.State.Employees[0].TerminatedOn = new DateOnly(2026, 6, 1);
        var id = web.State.Employees[0].Id;

        var page = await WebHarness.GetAsync(client, $"/employees/{id}/edit");

        Assert.Contains($"href=\"/employees/{id}/data-export\"", page);
    }

    [Fact]
    public async Task A_new_employee_has_nothing_to_download()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);

        var page = await WebHarness.GetAsync(client, "/employees/new");

        Assert.DoesNotContain("Download personal data", page);
    }

    [Fact]
    public async Task HR_gets_the_file_of_the_employee_as_an_attachment_that_is_not_stored()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);
        var id = web.State.Employees[0].Id;

        var response = await client.GetAsync($"/employees/{id}/data-export");

        await AssertFileAsync(response, web.State.PersonalData);
        Assert.Contains(web.State.Calls, call => call.Path == $"/employees/{id}/data-export");
    }

    [Theory]
    [InlineData(Employee)]
    [InlineData(Manager)]
    [InlineData(Admin)]
    [InlineData(Platform)]
    public async Task Another_role_does_not_get_the_file_of_an_employee(string email)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email);
        var path = $"/employees/{web.State.Employees[0].Id}/data-export";

        var response = await client.GetAsync(path);

        Assert.Equal("/not-found", response.Headers.Location?.OriginalString);
        Assert.DoesNotContain(web.State.Calls, call => call.Path == path);
    }

    // Whoever is linked to an employee after signing in must see it too, so the menu never depends on the record.
    [Theory]
    [InlineData(Employee, "en", "Download my data")]
    [InlineData(Manager, "en", "Download my data")]
    [InlineData(Hr, "es", "Descargar mis datos")]
    [InlineData(Admin, "es", "Descargar mis datos")]
    public async Task The_menu_offers_their_own_data_to_every_account_of_the_company(string email, string language, string text)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(email, language);

        var page = await WebHarness.GetAsync(client, "/account");

        Assert.Contains($"href=\"{Own}\"", page);
        Assert.Contains(text, page);
    }

    [Fact]
    public async Task The_menu_does_not_offer_it_to_the_platform_administrator()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Platform);

        var page = await WebHarness.GetAsync(client, "/account");

        Assert.DoesNotContain($"href=\"{Own}\"", page);
    }

    [Fact]
    public async Task Changing_the_password_keeps_the_link()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Employee);

        var changed = await WebHarness.PostFormAsync(client, "/change-password", "/change-password", new()
        {
            ["currentPassword"] = FakeApiState.Password,
            ["newPassword"] = "Another-Horse-10",
            ["confirmPassword"] = "Another-Horse-10",
        });
        var page = await WebHarness.GetAsync(client, "/account");

        Assert.Equal(HttpStatusCode.Redirect, changed.StatusCode);
        Assert.Contains($"href=\"{Own}\"", page);
    }

    [Theory]
    [InlineData(Employee)]
    [InlineData(Manager)]
    [InlineData(Hr)]
    [InlineData(Admin)]
    public async Task Anyone_of_the_company_downloads_their_own_file(string email)
    {
        await using var web = new WebHarness();
        web.State.Accounts[email].HasEmployee = true;
        var client = await web.SignedInAsync(email);

        var response = await client.GetAsync(Own);

        await AssertFileAsync(response, web.State.PersonalData);
    }

    [Theory]
    [InlineData("en", "This account has no employee record, so there is no personal data to download.")]
    [InlineData("es", "Esta cuenta no tiene ficha de empleado, así que no hay datos personales que descargar.")]
    public async Task Without_an_employee_record_the_account_screen_says_why_there_is_no_file(string language, string message)
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Employee, language);

        var response = await client.GetAsync(Own);

        Assert.Equal("/account?error=no-employee", response.Headers.Location?.OriginalString);
        var page = await WebHarness.GetAsync(client, "/account?error=no-employee");
        Assert.Contains(message, page);
        Assert.DoesNotContain("could not be downloaded", page);
    }

    [Fact]
    public async Task Without_a_session_it_asks_to_sign_in()
    {
        await using var web = new WebHarness();

        var response = await web.CreateClient().GetAsync(Own);

        Assert.StartsWith("/login", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task A_session_the_api_no_longer_accepts_ends()
    {
        await using var web = new WebHarness();
        web.State.Accounts[Employee].HasEmployee = true;
        var client = await web.SignedInAsync(Employee);
        web.State.RejectedSessions.Add(Employee);

        var response = await client.GetAsync(Own);

        Assert.Equal("/session-ended", response.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData("en", "The data could not be downloaded.")]
    [InlineData("es", "No se pudieron descargar los datos.")]
    public async Task When_the_api_does_not_answer_the_screen_says_so(string language, string message)
    {
        await using var web = new WebHarness();
        web.State.Accounts[Hr].HasEmployee = true;
        var client = await web.SignedInAsync(Hr, language);
        var id = web.State.Employees[0].Id;
        web.State.Unreachable = true;

        var own = await client.GetAsync(Own);
        var other = await client.GetAsync($"/employees/{id}/data-export");

        Assert.Equal("/account?error=data-export", own.Headers.Location?.OriginalString);
        Assert.Equal($"/employees/{id}/edit?error=data-export", other.Headers.Location?.OriginalString);
        Assert.Contains(message, await WebHarness.GetAsync(client, "/account?error=data-export"));
        web.State.Unreachable = false;
        Assert.Contains(message, await WebHarness.GetAsync(client, $"/employees/{id}/edit?error=data-export"));
    }

    [Fact]
    public async Task Saving_the_record_afterwards_does_not_repeat_the_failure()
    {
        await using var web = new WebHarness();
        var client = await web.SignedInAsync(Hr);
        var path = $"/employees/{web.State.Employees[0].Id}/edit?error=data-export";

        var response = await WebHarness.PostFormAsync(client, path, path, new() { ["_handler"] = "employee", ["Model.FirstName"] = "Ana" });
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("name=\"Model.FirstName\"", page);
        Assert.DoesNotContain("The data could not be downloaded.", page);
    }

    private static async Task AssertFileAsync(HttpResponseMessage response, byte[] expected)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("personal-data.json", response.Content.Headers.ContentDisposition?.FileName);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal(expected, await response.Content.ReadAsByteArrayAsync());
    }
}

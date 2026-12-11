using System.Text.RegularExpressions;

namespace CoreHr.E2E.Tests;

public sealed class PrivacyTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    private const string Submit = "form.sign-in-form button[type=submit]";

    private static readonly ViewportSize Phone = new() { Width = 390, Height = 844 };

    // The walk registers its own employee, because anonymizing cannot be undone.
    // It runs on a phone, so the confirmation is also checked not to overflow.
    [E2EFact]
    public Task Hr_downloads_the_data_of_an_employee_terminates_and_anonymizes_them() => browser.RunAsync(async page =>
    {
        await HrAccounts.InviteAndSignInAsync(browser, page);

        var key = Guid.NewGuid().ToString("N");
        var lastName = $"Privado {key}";
        var email = $"e2e-privacy-{key}@andina.example";

        await page.GotoAsync("/employees/new");
        await page.Locator("#firstName").FillAsync("Prueba");
        await page.Locator("#lastName").FillAsync(lastName);
        await page.Locator("#documentNumber").FillAsync(key);
        await page.Locator("#workEmail").FillAsync(email);
        await page.Locator("#hireDate").FillAsync("2026-04-15");

        // The first option of each list only asks to choose; the demo company has real ones after it.
        foreach (var list in new[] { "#documentTypeId", "#positionId", "#departmentId" })
        {
            await page.Locator(list).SelectOptionAsync(new SelectOptionValue { Index = 1 });
        }

        await page.Locator(Submit).ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/employees[?]created=true"));

        await page.GotoAsync($"/employees?name={key}");
        await page.Locator($".employee-list a:has-text('{lastName}')").ClickAsync();
        await Assertions.Expect(page.Locator("#managerEmail")).ToBeVisibleAsync();
        var record = page.Url;

        // The file carries what the record holds.
        var download = await page.RunAndWaitForDownloadAsync(
            () => page.Locator("a[href$='/data-export']:not([href$='me/data-export'])").ClickAsync());
        Assert.Equal("personal-data.json", download.SuggestedFilename);
        var data = await File.ReadAllTextAsync(await download.PathAsync());
        Assert.Contains(lastName, data);
        Assert.Contains(email, data);

        await page.Locator("a.danger-link").ClickAsync();
        await Assertions.Expect(page.Locator("#reason")).ToBeVisibleAsync();
        await page.Locator("#terminatedOn").FillAsync("2026-06-01");
        await page.Locator("#reason").SelectOptionAsync("resignation");
        await page.Locator(Submit).ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/employees[?]terminated=true"));

        await page.GotoAsync(record);
        await page.Locator("a[href$='/anonymize']").ClickAsync();
        await Assertions.Expect(page.Locator("button.danger")).ToBeVisibleAsync();
        await AssertNoSidewaysScrollAsync(page);
        await page.Locator("button.danger").ClickAsync();

        // The record says what happened, no longer tells who it was and cannot be brought back.
        await Assertions.Expect(page).ToHaveURLAsync(record);
        await Assertions.Expect(page.Locator(".mud-main-content")).ToContainTextAsync("Este empleado fue anonimizado.");
        await Assertions.Expect(page.Locator(".mud-main-content")).Not.ToContainTextAsync(key);
        await Assertions.Expect(page.Locator("a[href$='/rehire']")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("a[href$='/anonymize']")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator(".employee-history tbody tr")).ToHaveCountAsync(2);
        await AssertNoSidewaysScrollAsync(page);

        // Nor can it be found by the old name.
        await page.GotoAsync($"/employees?name={key}&status=terminated");
        await Assertions.Expect(page.Locator($".employee-list a:has-text('{lastName}')")).ToHaveCountAsync(0);
    }, Phone);

    private static async Task AssertNoSidewaysScrollAsync(IPage page)
    {
        // Spanish texts are the longest ones, so widths are measured with them.
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("lang", "es");

        var excess = await page.EvaluateAsync<int>(
            "() => document.documentElement.scrollWidth - document.documentElement.clientWidth");

        Assert.True(excess <= 0, $"{page.Url} is {excess} px wider than the screen.");
    }
}

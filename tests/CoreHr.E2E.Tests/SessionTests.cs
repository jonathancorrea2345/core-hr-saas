using System.Text.RegularExpressions;

namespace CoreHr.E2E.Tests;

public sealed class SessionTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    [E2EFact]
    public async Task Signing_in_and_out_controls_access_to_protected_pages()
    {
        await using var context = await browser.NewContextAsync();
        var page = await context.NewPageAsync();

        // An address that does not exist, so repeated runs never lock the demo account.
        await page.SignInAsync($"nobody-{Guid.NewGuid():N}@andina.example", "Wrong-Password-1!");

        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/login[?]error=invalid"));
        await Assertions.Expect(page.Locator(".mud-alert")).ToBeVisibleAsync();

        await page.SignInAsync(DemoAccounts.CompanyAdmin, DemoAccounts.Password);

        await Assertions.Expect(page).Not.ToHaveURLAsync(new Regex("/login"));
        await page.GotoAsync("/account");
        await Assertions.Expect(page.Locator(".account-data")).ToContainTextAsync(DemoAccounts.CompanyAdmin);

        await page.Locator("form[action='/logout'] button[type=submit]").ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/login$"));

        await page.GotoAsync("/account");
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/login[?]"));
    }
}

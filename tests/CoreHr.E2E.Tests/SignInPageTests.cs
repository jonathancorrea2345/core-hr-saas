namespace CoreHr.E2E.Tests;

public sealed class SignInPageTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    [E2EFact]
    public async Task The_sign_in_page_offers_the_credential_fields()
    {
        await using var context = await browser.NewContextAsync();
        var page = await context.NewPageAsync();

        await page.GotoAsync("/login");

        await Assertions.Expect(page.Locator("input[type=email]")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("input[type=password]")).ToBeVisibleAsync();
    }
}

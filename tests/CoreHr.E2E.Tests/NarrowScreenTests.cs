using System.Text.RegularExpressions;

namespace CoreHr.E2E.Tests;

public sealed class NarrowScreenTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    private static readonly ViewportSize Phone = new() { Width = 390, Height = 844 };

    [E2EFact]
    public Task Public_and_company_admin_screens_fit_a_phone() => browser.RunAsync(async page =>
    {
        await AssertFitsAsync(page, "/login");
        // The form is shown for any link; nothing is submitted.
        await AssertFitsAsync(page, "/accept-invitation?email=someone%40andina.example&token=unused");

        await page.SignInAsync(DemoAccounts.CompanyAdmin, DemoAccounts.Password);
        await Assertions.Expect(page).Not.ToHaveURLAsync(new Regex("/login"));

        await AssertFitsAsync(page, "/account");
        await AssertFitsAsync(page, "/users");
    }, Phone);

    [E2EFact]
    public Task Hr_screens_fit_a_phone() => browser.RunAsync(async page =>
    {
        await HrAccounts.InviteAndSignInAsync(browser, page);

        // The demo company always has departments and positions to fill these lists.
        foreach (var listPath in new[] { "/departments", "/positions" })
        {
            await AssertFitsAsync(page, listPath);

            await page.Locator("a[href$='/delete']").First.ClickAsync();
            await Assertions.Expect(page.Locator("form[action$='/delete']")).ToBeVisibleAsync();
            await AssertNoSidewaysScrollAsync(page);
        }
    }, Phone);

    private static async Task AssertFitsAsync(IPage page, string path)
    {
        await page.GotoAsync(path);
        await AssertNoSidewaysScrollAsync(page);
    }

    private static async Task AssertNoSidewaysScrollAsync(IPage page)
    {
        var excess = await page.EvaluateAsync<int>(
            "() => document.documentElement.scrollWidth - document.documentElement.clientWidth");

        Assert.True(excess <= 0, $"{page.Url} is {excess} px wider than the screen.");
    }
}

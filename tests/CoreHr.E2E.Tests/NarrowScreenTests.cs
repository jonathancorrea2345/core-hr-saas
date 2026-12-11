using System.Text.RegularExpressions;

namespace CoreHr.E2E.Tests;

public sealed class NarrowScreenTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    private static readonly ViewportSize Phone = new() { Width = 390, Height = 844 };

    [E2EFact]
    public Task Public_and_company_admin_screens_fit_a_phone() => browser.RunAsync(async page =>
    {
        await AssertFitsAsync(page, "/login", "form[action='/login']");
        // The form is shown for any link; nothing is submitted.
        await AssertFitsAsync(page, "/accept-invitation?email=someone%40andina.example&token=unused", "#newPassword");

        await page.SignInAsync(DemoAccounts.CompanyAdmin, DemoAccounts.Password);
        await Assertions.Expect(page).Not.ToHaveURLAsync(new Regex("/login"));

        await AssertFitsAsync(page, "/account", ".account-data");
        await AssertFitsAsync(page, "/users", ".data-table");
        // The news screens do not depend on there being news, so they are found by their title and their form.
        await AssertFitsAsync(page, "/news", "h1");
        await AssertFitsAsync(page, "/news/new", "#title");
    }, Phone);

    [E2EFact]
    public Task Hr_screens_fit_a_phone() => browser.RunAsync(async page =>
    {
        await HrAccounts.InviteAndSignInAsync(browser, page);

        // The demo company always has departments and positions to fill these lists.
        foreach (var (listPath, list) in new[] { ("/departments", ".department-tree"), ("/positions", ".data-table") })
        {
            await AssertFitsAsync(page, listPath, list);

            await page.Locator("a[href$='/delete']").First.ClickAsync();
            await Assertions.Expect(page.Locator("form[action$='/delete']")).ToBeVisibleAsync();
            await AssertNoSidewaysScrollAsync(page);
        }
    }, Phone);

    [E2EFact]
    public Task Employee_screens_fit_a_phone() => browser.RunAsync(async page =>
    {
        await HrAccounts.InviteAndSignInAsync(browser, page);

        // A list is as wide as its longest option, so one position gets a long name for the length of this test.
        var position = $"Coordinador de operaciones y transporte internacional de la zona norte {Guid.NewGuid():N}"[..90];
        await page.GotoAsync("/positions");
        await page.Locator("#name").FillAsync(position);
        await page.Locator("form[action='/positions/create'] button[type=submit]").ClickAsync();
        await Assertions.Expect(page.Locator($"input[name=name][value='{position}']")).ToBeVisibleAsync();

        // The demo company always has employees to fill the list.
        await AssertFitsAsync(page, "/employees", ".employee-list");
        await AssertFitsAsync(page, "/employees/new", "#address");

        await page.GotoAsync("/employees");
        await page.Locator(".employee-list a").First.ClickAsync();
        await Assertions.Expect(page.Locator("#address")).ToBeVisibleAsync();
        await AssertNoSidewaysScrollAsync(page);

        await page.GotoAsync("/positions");
        await page.Locator($".row-actions:has(input[value='{position}']) a[href$='/delete']").ClickAsync();
        await page.Locator("form[action$='/delete'] button[type=submit]").ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/positions[?]deleted=true"));
    }, Phone);

    // Waiting for the content of each screen keeps a redirect or an error page from counting as fitting.
    private static async Task AssertFitsAsync(IPage page, string path, string content)
    {
        await page.GotoAsync(path);
        await Assertions.Expect(page.Locator(content)).ToBeVisibleAsync();
        await AssertNoSidewaysScrollAsync(page);
    }

    private static async Task AssertNoSidewaysScrollAsync(IPage page)
    {
        // Spanish texts are the longest ones, so widths are measured with them.
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("lang", "es");

        var excess = await page.EvaluateAsync<int>(
            "() => document.documentElement.scrollWidth - document.documentElement.clientWidth");

        Assert.True(excess <= 0, $"{page.Url} is {excess} px wider than the screen.");
    }
}

namespace CoreHr.E2E.Tests;

public sealed class InvitationTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    [E2EFact]
    public async Task An_invited_hr_person_sets_a_password_and_reaches_the_hr_screens()
    {
        await using var context = await browser.NewContextAsync();
        var page = await context.NewPageAsync();

        await HrAccounts.InviteAndSignInAsync(browser, page);

        // Only HR gets the departments form.
        await page.GotoAsync("/departments");
        await Assertions.Expect(page.Locator("form[action='/departments/create']")).ToBeVisibleAsync();
    }
}

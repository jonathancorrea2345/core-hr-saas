namespace CoreHr.E2E.Tests;

public sealed class InvitationTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    [E2EFact]
    public Task An_invited_hr_person_sets_a_password_and_reaches_the_hr_screens() => browser.RunAsync(async page =>
    {
        await HrAccounts.InviteAndSignInAsync(browser, page);

        // Only HR gets the departments form.
        await page.GotoAsync("/departments");
        await Assertions.Expect(page.Locator("form[action='/departments/create']")).ToBeVisibleAsync();
    });
}

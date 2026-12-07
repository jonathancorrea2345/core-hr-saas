using System.Text.RegularExpressions;

namespace CoreHr.E2E.Tests;

/// <summary>The demo companies have no HR account, so each test that needs one invites its own.</summary>
public static class HrAccounts
{
    private const string Password = "E2e-Invited-2026!";

    /// <summary>Invites a new HR person, accepts the mailed link and leaves the page signed in as them.</summary>
    public static async Task InviteAndSignInAsync(BrowserFixture browser, IPage page)
    {
        var email = $"hr-{Guid.NewGuid():N}@andina.example";

        await using (var adminContext = await browser.NewContextAsync())
        {
            var admin = await adminContext.NewPageAsync();
            await admin.SignInAsync(DemoAccounts.CompanyAdmin, DemoAccounts.Password);
            await Assertions.Expect(admin).Not.ToHaveURLAsync(new Regex("/login"));

            await admin.GotoAsync("/users");
            await admin.Locator("#email").FillAsync(email);
            await admin.Locator("#role").SelectOptionAsync("Hr");
            await admin.Locator("form[action='/users/invite'] button[type=submit]").ClickAsync();
            await Assertions.Expect(admin).ToHaveURLAsync(new Regex("/users[?]invited=true"));
        }

        await page.GotoAsync(await Mailbox.LinkSentToAsync(email, "/accept-invitation"));
        await page.Locator("#newPassword").FillAsync(Password);
        await page.Locator("form[action='/accept-invitation'] button[type=submit]").ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/login[?]accepted=true"));

        await page.SignInAsync(email, Password);
        await Assertions.Expect(page).Not.ToHaveURLAsync(new Regex("/login"));
    }
}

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

        await browser.RunAsync(async admin =>
        {
            await admin.SignInAsync(DemoAccounts.CompanyAdmin, DemoAccounts.Password);
            await Assertions.Expect(admin).Not.ToHaveURLAsync(new Regex("/login"));

            await admin.GotoAsync("/users");
            await admin.Locator("#email").FillAsync(email);
            await admin.Locator("#role").SelectOptionAsync("Hr");
            await admin.Locator("form[action='/users/invite'] button[type=submit]").ClickAsync();
            await Assertions.Expect(admin).ToHaveURLAsync(new Regex("/users[?]invited=true"));
        });

        await page.GotoAsync(await Mailbox.LinkSentToAsync(email, "/accept-invitation"));
        await page.Locator("#newPassword").FillAsync(Password);
        await page.Locator("form[action='/accept-invitation'] button[type=submit]").ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/login[?]accepted=true"));

        await page.SignInAsync(email, Password);
        await Assertions.Expect(page).Not.ToHaveURLAsync(new Regex("/login"));
    }
}

/// <summary>Accounts of the other roles, invited by the administrator of the demo company as a company does it.</summary>
public static class InvitedAccounts
{
    public const string Password = "E2e-Invited-2026!";

    /// <summary>Invites the address with the role. The link in the mail is used later, with <see cref="AcceptAndSignInAsync"/>.</summary>
    public static Task InviteAsync(BrowserFixture browser, string email, string role) => browser.RunAsync(async admin =>
    {
        await admin.SignInAsync(DemoAccounts.CompanyAdmin, DemoAccounts.Password);
        await Assertions.Expect(admin).Not.ToHaveURLAsync(new Regex("/login"));

        await admin.GotoAsync("/users");
        await admin.Locator("#email").FillAsync(email);
        await admin.Locator("#role").SelectOptionAsync(role);
        await admin.Locator("form[action='/users/invite'] button[type=submit]").ClickAsync();
        await Assertions.Expect(admin).ToHaveURLAsync(new Regex("/users[?]invited=true"));
    });

    /// <summary>Accepts the mailed link, sets the password and leaves the page signed in.</summary>
    public static async Task AcceptAndSignInAsync(IPage page, string email)
    {
        await page.GotoAsync(await Mailbox.LinkSentToAsync(email, "/accept-invitation"));
        await page.Locator("#newPassword").FillAsync(Password);
        await page.Locator("form[action='/accept-invitation'] button[type=submit]").ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/login[?]accepted=true"));

        await page.SignInAsync(email, Password);
        await Assertions.Expect(page).Not.ToHaveURLAsync(new Regex("/login"));
    }
}

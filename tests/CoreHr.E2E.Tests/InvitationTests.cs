using System.Text.RegularExpressions;

namespace CoreHr.E2E.Tests;

public sealed class InvitationTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    [E2EFact]
    public async Task An_invited_hr_person_sets_a_password_and_manages_departments()
    {
        var email = $"hr-{Guid.NewGuid():N}@andina.example";
        const string password = "E2e-Invited-2026!";

        await using var adminContext = await browser.NewContextAsync();
        var admin = await adminContext.NewPageAsync();
        await admin.SignInAsync(DemoAccounts.CompanyAdmin, DemoAccounts.Password);
        await Assertions.Expect(admin).Not.ToHaveURLAsync(new Regex("/login"));

        await admin.GotoAsync("/users");
        await admin.Locator("#email").FillAsync(email);
        await admin.Locator("#role").SelectOptionAsync("Hr");
        await admin.Locator("form[action='/users/invite'] button[type=submit]").ClickAsync();
        await Assertions.Expect(admin).ToHaveURLAsync(new Regex("/users[?]invited=true"));

        // A separate context: the invited person has no session.
        await using var invitedContext = await browser.NewContextAsync();
        var invited = await invitedContext.NewPageAsync();
        await invited.GotoAsync(await Mailbox.LinkSentToAsync(email, "/accept-invitation"));
        await invited.Locator("#newPassword").FillAsync(password);
        await invited.Locator("form[action='/accept-invitation'] button[type=submit]").ClickAsync();
        await Assertions.Expect(invited).ToHaveURLAsync(new Regex("/login[?]accepted=true"));

        await invited.SignInAsync(email, password);
        await Assertions.Expect(invited).Not.ToHaveURLAsync(new Regex("/login"));

        // Only HR gets the departments form.
        await invited.GotoAsync("/departments");
        await Assertions.Expect(invited.Locator("form[action='/departments/create']")).ToBeVisibleAsync();
    }
}

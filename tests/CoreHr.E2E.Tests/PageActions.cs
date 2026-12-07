namespace CoreHr.E2E.Tests;

public static class PageActions
{
    public static async Task SignInAsync(this IPage page, string email, string password)
    {
        await page.GotoAsync("/login");
        await page.Locator("#email").FillAsync(email);
        await page.Locator("#password").FillAsync(password);
        await page.Locator("form[action='/login'] button[type=submit]").ClickAsync();
    }
}

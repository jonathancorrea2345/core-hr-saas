using System.Text.RegularExpressions;

namespace CoreHr.E2E.Tests;

public sealed class OrganizationTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    // Each row is found by the name the server rendered in its field.
    [E2EFact]
    public Task Hr_creates_renames_and_deletes_a_department() =>
        CreateRenameAndDeleteAsync("/departments", "form.department-row");

    [E2EFact]
    public Task Hr_creates_renames_and_deletes_a_position() =>
        CreateRenameAndDeleteAsync("/positions", ".row-actions");

    private Task CreateRenameAndDeleteAsync(string listPath, string rowSelector) => browser.RunAsync(async page =>
    {
        await HrAccounts.InviteAndSignInAsync(browser, page);

        var name = $"E2E {Guid.NewGuid():N}";
        var renamed = $"{name} renamed";
        ILocator Field(string value) => page.Locator($"input[name=name][value='{value}']");
        ILocator Row(string value) => page.Locator($"{rowSelector}:has(input[value='{value}'])");

        await page.GotoAsync(listPath);
        await page.Locator("#name").FillAsync(name);
        await page.Locator($"form[action='{listPath}/create'] button[type=submit]").ClickAsync();
        await Assertions.Expect(Field(name)).ToBeVisibleAsync();

        await Row(name).Locator("input[name=name]").FillAsync(renamed);
        await Row(name).Locator("button[type=submit]").ClickAsync();
        await Assertions.Expect(Field(renamed)).ToBeVisibleAsync();
        await Assertions.Expect(Field(name)).ToHaveCountAsync(0);

        await Row(renamed).Locator("a[href$='/delete']").ClickAsync();
        await page.Locator("form[action$='/delete'] button[type=submit]").ClickAsync();
        // A list that failed to load has no rows either, so first require that the deletion was accepted.
        await Assertions.Expect(page).ToHaveURLAsync(new Regex($"{listPath}[?]deleted=true"));
        await Assertions.Expect(Field(renamed)).ToHaveCountAsync(0);
    });
}

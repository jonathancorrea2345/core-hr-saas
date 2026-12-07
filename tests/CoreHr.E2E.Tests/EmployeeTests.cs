using System.Text.RegularExpressions;

namespace CoreHr.E2E.Tests;

public sealed class EmployeeTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    private const string Submit = "form.sign-in-form button[type=submit]";

    // Employees are never deleted, so each run registers its own, with values no other run uses.
    [E2EFact]
    public Task Hr_registers_finds_and_edits_an_employee() => browser.RunAsync(async page =>
    {
        await HrAccounts.InviteAndSignInAsync(browser, page);

        var key = Guid.NewGuid().ToString("N");
        var lastName = $"E2E {key}";
        var email = $"e2e-{key}@andina.example";
        var row = page.Locator($".employee-list a:has-text('{lastName}')");

        await page.GotoAsync("/employees");
        await page.Locator("a[href='/employees/new']").ClickAsync();
        await FillAsync(page, lastName, email, key);
        await page.Locator(Submit).ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/employees[?]created=true"));

        // The same work email is refused, and what was typed stays on the screen.
        await page.GotoAsync("/employees/new");
        await FillAsync(page, lastName, email, $"{key}-2");
        await page.Locator(Submit).ClickAsync();
        await Assertions.Expect(page.GetByText("Otro empleado ya tiene este correo laboral.")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#documentNumber")).ToHaveValueAsync($"{key}-2");
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/employees/new$"));

        await page.GotoAsync("/employees");
        await page.Locator("#name").FillAsync(key);
        await page.Locator(Submit).ClickAsync();
        await Assertions.Expect(row).ToHaveCountAsync(1);

        await row.ClickAsync();
        await page.Locator("#phone").FillAsync("300 123 4567");
        await page.Locator(Submit).ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/employees[?]saved=true"));

        await page.GotoAsync($"/employees?name={key}");
        await row.ClickAsync();
        await Assertions.Expect(page.Locator("#phone")).ToHaveValueAsync("300 123 4567");
    });

    private static async Task FillAsync(IPage page, string lastName, string email, string documentNumber)
    {
        await page.Locator("#firstName").FillAsync("Prueba");
        await page.Locator("#lastName").FillAsync(lastName);
        await page.Locator("#documentNumber").FillAsync(documentNumber);
        await page.Locator("#workEmail").FillAsync(email);
        await page.Locator("#hireDate").FillAsync("2026-04-15");

        // The first option of each list only asks to choose; the demo company has real ones after it.
        foreach (var list in new[] { "#documentTypeId", "#positionId", "#departmentId" })
        {
            await page.Locator(list).SelectOptionAsync(new SelectOptionValue { Index = 1 });
        }
    }
}

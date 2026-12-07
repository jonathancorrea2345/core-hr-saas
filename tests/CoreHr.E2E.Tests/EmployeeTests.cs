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

    [E2EFact]
    public Task Hr_assigns_a_manager_and_reads_the_history() => browser.RunAsync(async page =>
    {
        await HrAccounts.InviteAndSignInAsync(browser, page);

        var key = Guid.NewGuid().ToString("N");
        var bossEmail = $"e2e-boss-{key}@andina.example";
        var email = $"e2e-{key}@andina.example";
        var history = page.Locator(".employee-history tbody tr");

        await RegisterAsync(page, $"Jefe {key}", bossEmail, $"{key}-boss");
        await RegisterAsync(page, $"E2E {key}", email, key);

        await OpenAsync(page, key, $"E2E {key}");
        var address = page.Url;
        await Assertions.Expect(history).ToHaveCountAsync(1);
        await page.Locator("#managerEmail").FillAsync(bossEmail);
        await page.Locator("#effectiveFrom").FillAsync("2026-06-01");
        await SaveAsync(page);

        // Another position, from the day the form offers.
        await page.GotoAsync(address);
        await page.Locator("#positionId").SelectOptionAsync(new SelectOptionValue { Index = 2 });
        await SaveAsync(page);

        await page.GotoAsync(address);
        await Assertions.Expect(history).ToHaveCountAsync(3);
        await Assertions.Expect(history.Nth(0)).ToContainTextAsync($"Jefe {key}");
        await Assertions.Expect(history.Nth(1)).ToContainTextAsync("1/6/2026");
        await Assertions.Expect(history.Nth(2)).ToContainTextAsync("15/4/2026");

        // The manager cannot report to someone who reports to them.
        await OpenAsync(page, key, $"Jefe {key}");
        await page.Locator("#managerEmail").FillAsync(email);
        await page.Locator(Submit).ClickAsync();
        await Assertions.Expect(page.GetByText("El jefe no puede ser la misma persona ni alguien que le reporta."))
            .ToBeVisibleAsync();

        // The history also has to fit a phone.
        await page.SetViewportSizeAsync(390, 844);
        await page.GotoAsync(address);
        await Assertions.Expect(history).ToHaveCountAsync(3);
        Assert.Equal(0, await page.EvaluateAsync<int>(
            "() => document.documentElement.scrollWidth - document.documentElement.clientWidth"));
    });

    private static async Task RegisterAsync(IPage page, string lastName, string email, string documentNumber)
    {
        await page.GotoAsync("/employees/new");
        await FillAsync(page, lastName, email, documentNumber);
        await page.Locator(Submit).ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/employees[?]created=true"));
    }

    private static async Task OpenAsync(IPage page, string search, string lastName)
    {
        await page.GotoAsync($"/employees?name={search}");
        await page.Locator($".employee-list a:has-text('{lastName}')").ClickAsync();
        await Assertions.Expect(page.Locator("#managerEmail")).ToBeVisibleAsync();
    }

    private static async Task SaveAsync(IPage page)
    {
        await page.Locator(Submit).ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/employees[?]saved=true"));
    }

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

using System.Text.RegularExpressions;

namespace CoreHr.E2E.Tests;

public sealed class TerminationTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    private const string Submit = "form.sign-in-form button[type=submit]";

    private static readonly ViewportSize Phone = new() { Width = 390, Height = 844 };

    // Employees are never deleted, so each run registers its own, with values no other run uses.
    // The whole walk runs on a phone: its screens are the ones that must not overflow.
    [E2EFact]
    public Task Hr_terminates_a_manager_reassigning_the_report_and_rehires_them() => browser.RunAsync(async page =>
    {
        await HrAccounts.InviteAndSignInAsync(browser, page);

        var key = Guid.NewGuid().ToString("N");
        var bossName = $"Jefe {key}";
        var reportEmail = $"e2e-{key}@andina.example";
        var successorEmail = $"e2e-relevo-{key}@andina.example";
        var bossEmail = $"e2e-boss-{key}@andina.example";

        await RegisterAsync(page, bossName, bossEmail, $"{key}-boss");
        await RegisterAsync(page, $"Relevo {key}", successorEmail, $"{key}-relevo");
        await RegisterAsync(page, $"E2E {key}", reportEmail, key);

        // The report works for the boss from before the termination.
        await OpenAsync(page, key, $"E2E {key}");
        await page.Locator("#managerEmail").FillAsync(bossEmail);
        await page.Locator("#effectiveFrom").FillAsync("2026-05-01");
        await page.Locator(Submit).ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/employees[?]saved=true"));

        // The boss leaves, and their report goes to the successor.
        await OpenAsync(page, key, bossName);
        await page.Locator("a.danger-link").ClickAsync();
        await Assertions.Expect(page.Locator("#reason")).ToBeVisibleAsync();
        await AssertNoSidewaysScrollAsync(page);
        await page.Locator("#terminatedOn").FillAsync("2026-06-01");
        await page.Locator("#reason").SelectOptionAsync("resignation");
        await page.Locator("#newManagerEmail").FillAsync(successorEmail);
        await page.Locator(Submit).ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/employees[?]terminated=true"));

        // They are no longer among the active ones, but they are among those who left.
        var boss = page.Locator($".employee-list a:has-text('{bossName}')");
        await page.GotoAsync($"/employees?name={key}");
        await Assertions.Expect(page.Locator($".employee-list a:has-text('E2E {key}')")).ToHaveCountAsync(1);
        await Assertions.Expect(boss).ToHaveCountAsync(0);
        await page.GotoAsync($"/employees?name={key}&status=terminated");
        await Assertions.Expect(boss).ToHaveCountAsync(1);

        // The report has the successor now.
        await OpenAsync(page, key, $"E2E {key}");
        await Assertions.Expect(page.Locator("#managerEmail")).ToHaveValueAsync(successorEmail);

        // The record of whoever left says so, has no form and leads to the rehire.
        await page.GotoAsync($"/employees?name={key}&status=terminated");
        await boss.ClickAsync();
        await Assertions.Expect(page.Locator("a[href$='/rehire']")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#managerEmail")).ToHaveCountAsync(0);
        await AssertNoSidewaysScrollAsync(page);
        await page.Locator("a[href$='/rehire']").ClickAsync();
        await Assertions.Expect(page.Locator("#rehiredOn")).ToBeVisibleAsync();
        await AssertNoSidewaysScrollAsync(page);

        // The rehire asks for what they come back to.
        await page.Locator("#positionId").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await page.Locator("#departmentId").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await page.Locator(Submit).ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/employees[?]rehired=true"));

        // They are active again, and the history tells both facts.
        await page.GotoAsync($"/employees?name={key}");
        await Assertions.Expect(boss).ToHaveCountAsync(1);
        await boss.ClickAsync();
        var history = page.Locator(".employee-history tbody tr");
        await Assertions.Expect(history).ToHaveCountAsync(3);
        await Assertions.Expect(history.Nth(1)).ToContainTextAsync("Dejó la empresa (Renuncia)");
        await Assertions.Expect(history.Nth(2)).ToContainTextAsync("15/4/2026");
        await AssertNoSidewaysScrollAsync(page);
    }, Phone);

    private static async Task RegisterAsync(IPage page, string lastName, string email, string documentNumber)
    {
        await page.GotoAsync("/employees/new");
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

        await page.Locator(Submit).ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/employees[?]created=true"));
    }

    private static async Task OpenAsync(IPage page, string search, string lastName)
    {
        await page.GotoAsync($"/employees?name={search}");
        await page.Locator($".employee-list a:has-text('{lastName}')").ClickAsync();
        await Assertions.Expect(page.Locator("#managerEmail")).ToBeVisibleAsync();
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

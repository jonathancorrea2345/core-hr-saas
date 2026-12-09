using System.Text.RegularExpressions;

namespace CoreHr.E2E.Tests;

public sealed class RoleAccessTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    private const string Submit = "form.sign-in-form button[type=submit]";
    private static readonly ViewportSize Phone = new() { Width = 390, Height = 844 };

    // Employees are never deleted, so each run registers its own, with values no other run uses.
    [E2EFact]
    public async Task A_manager_sees_the_team_without_personal_data_and_an_employee_edits_their_contact()
    {
        var key = Guid.NewGuid().ToString("N");
        var bossEmail = $"e2e-jefe-{key}@andina.example";
        var reportEmail = $"e2e-equipo-{key}@andina.example";
        var phone = $"311{key[..7]}".Replace('a', '1').Replace('b', '2').Replace('c', '3').Replace('d', '4').Replace('e', '5').Replace('f', '6');

        // The manager is invited after being registered, the report before: the link is made either way.
        await InvitedAccounts.InviteAsync(browser, reportEmail, "Employee");
        await browser.RunAsync(async hr =>
        {
            await HrAccounts.InviteAndSignInAsync(browser, hr);
            await RegisterAsync(hr, $"Jefe {key}", bossEmail, $"{key}-jefe", null, null);
            await RegisterAsync(hr, $"Equipo {key}", reportEmail, $"{key}-equipo", bossEmail, phone);
        });
        await InvitedAccounts.InviteAsync(browser, bossEmail, "Manager");

        await browser.RunAsync(async manager =>
        {
            await InvitedAccounts.AcceptAndSignInAsync(manager, bossEmail);

            // The menu offers the manager their team and none of the screens of HR.
            await Assertions.Expect(manager.Locator("a[href='/team']")).ToBeVisibleAsync();
            await Assertions.Expect(manager.Locator("a[href='/employees']")).ToHaveCountAsync(0);

            await manager.Locator("a[href='/team']").ClickAsync();
            await Assertions.Expect(manager).ToHaveURLAsync(new Regex("/team$"));
            var rows = manager.Locator(".team-list tbody tr");
            await Assertions.Expect(rows).ToHaveCountAsync(2);
            await Assertions.Expect(rows.Filter(new() { HasText = $"Equipo {key}" })).ToHaveCountAsync(1);

            // Working data only: no phone, no link to a record.
            var body = manager.Locator("body");
            await Assertions.Expect(body).Not.ToContainTextAsync(phone);
            await Assertions.Expect(manager.Locator(".team-list a")).ToHaveCountAsync(0);
            await AssertNoSidewaysScrollAsync(manager);

            // The screens of HR are not theirs.
            await manager.GotoAsync("/employees");
            await Assertions.Expect(manager).ToHaveURLAsync(new Regex("/not-found"));
            await manager.GotoAsync("/me");
            await Assertions.Expect(manager).ToHaveURLAsync(new Regex("/not-found"));
        }, Phone);

        await browser.RunAsync(async employee =>
        {
            await InvitedAccounts.AcceptAndSignInAsync(employee, reportEmail);

            await Assertions.Expect(employee.Locator("a[href='/me']")).ToBeVisibleAsync();
            await Assertions.Expect(employee.Locator("a[href='/team']")).ToHaveCountAsync(0);
            await employee.GotoAsync("/me");

            // Their own record, with the boss they report to, and only the contact is a form.
            await Assertions.Expect(employee.Locator(".profile-data")).ToContainTextAsync(reportEmail);
            await Assertions.Expect(employee.Locator(".profile-data")).ToContainTextAsync($"Jefe {key}");
            await Assertions.Expect(employee.Locator("#workEmail")).ToHaveCountAsync(0);
            await Assertions.Expect(employee.Locator("#phone")).ToHaveValueAsync(phone);
            await AssertNoSidewaysScrollAsync(employee);

            var changed = $"{phone}0";
            await employee.Locator("#phone").FillAsync(changed);
            await employee.Locator("#address").FillAsync($"Calle {key[..6]}");
            await employee.Locator("form.sign-in-form:not([action^='/me/photo']) button[type=submit]").ClickAsync();
            await Assertions.Expect(employee).ToHaveURLAsync(new Regex("/me[?]saved=true"));
            await Assertions.Expect(employee.Locator("#phone")).ToHaveValueAsync(changed);
            await Assertions.Expect(employee.Locator("#address")).ToHaveValueAsync($"Calle {key[..6]}");
            await AssertNoSidewaysScrollAsync(employee);

            // Nobody else's records are theirs.
            await employee.GotoAsync("/team");
            await Assertions.Expect(employee).ToHaveURLAsync(new Regex("/not-found"));
            await employee.GotoAsync("/employees");
            await Assertions.Expect(employee).ToHaveURLAsync(new Regex("/not-found"));
        }, Phone);
    }

    internal static async Task RegisterAsync(IPage page, string lastName, string email, string documentNumber, string? managerEmail, string? phone)
    {
        await page.GotoAsync("/employees/new");
        await page.Locator("#firstName").FillAsync("Prueba");
        await page.Locator("#lastName").FillAsync(lastName);
        await page.Locator("#documentNumber").FillAsync(documentNumber);
        await page.Locator("#workEmail").FillAsync(email);
        await page.Locator("#hireDate").FillAsync("2026-04-15");

        foreach (var list in new[] { "#documentTypeId", "#positionId", "#departmentId" })
        {
            await page.Locator(list).SelectOptionAsync(new SelectOptionValue { Index = 1 });
        }

        if (managerEmail is not null)
        {
            await page.Locator("#managerEmail").FillAsync(managerEmail);
        }

        if (phone is not null)
        {
            await page.Locator("#phone").FillAsync(phone);
        }

        await page.Locator(Submit).ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/employees[?]created=true"));
    }

    internal static async Task AssertNoSidewaysScrollAsync(IPage page)
    {
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("lang", "es");

        var excess = await page.EvaluateAsync<int>(
            "() => document.documentElement.scrollWidth - document.documentElement.clientWidth");

        Assert.True(excess <= 0, $"{page.Url} is {excess} px wider than the screen.");
    }
}

using System.Text.RegularExpressions;

namespace CoreHr.E2E.Tests;

public sealed class OrgChartTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    private const string OnePixelPng = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/q842iQAAAABJRU5ErkJggg==";

    private static readonly ViewportSize Phone = new() { Width = 390, Height = 844 };

    // Employees are never deleted, so each run registers its own, with values no other run uses.
    [E2EFact]
    public async Task An_employee_opens_a_branch_of_the_org_chart_and_finds_someone_by_name()
    {
        var key = Guid.NewGuid().ToString("N");
        var topName = $"Cima {key}";
        var bossName = $"Jefe {key}";
        var reportName = $"Equipo {key}";
        var topEmail = $"e2e-cima-{key}@andina.example";
        var bossEmail = $"e2e-jefe-{key}@andina.example";
        var reportEmail = $"e2e-equipo-{key}@andina.example";

        // The report is the one who signs in: the chart is for any account of the company.
        await InvitedAccounts.InviteAsync(browser, reportEmail, "Employee");
        await browser.RunAsync(async hr =>
        {
            await HrAccounts.InviteAndSignInAsync(browser, hr);
            await RoleAccessTests.RegisterAsync(hr, topName, topEmail, $"{key}-cima", null, null);
            await RoleAccessTests.RegisterAsync(hr, bossName, bossEmail, $"{key}-jefe", topEmail, null);
            await RoleAccessTests.RegisterAsync(hr, reportName, reportEmail, $"{key}-equipo", bossEmail, null);
        });

        await browser.RunAsync(async employee =>
        {
            await InvitedAccounts.AcceptAndSignInAsync(employee, reportEmail);

            // Without a photo the card of the employee shows their initials; one they upload takes their place.
            await employee.GotoAsync("/me");
            await Assertions.Expect(employee.Locator(".profile-photo span.avatar")).ToBeVisibleAsync();
            var photo = Path.Combine(Path.GetTempPath(), $"photo-{key}.png");
            await File.WriteAllBytesAsync(photo, Convert.FromBase64String(OnePixelPng));
            try
            {
                await employee.Locator("#photo").SetInputFilesAsync(photo);
                await employee.Locator("form[action='/me/photo'] button[type=submit]").ClickAsync();
                await Assertions.Expect(employee).ToHaveURLAsync(new Regex("photo=saved"));
                await Assertions.Expect(employee.Locator(".profile-photo img.avatar")).ToBeVisibleAsync();
                await RoleAccessTests.AssertNoSidewaysScrollAsync(employee);
            }
            finally
            {
                File.Delete(photo);
            }

            await employee.Locator("a[href='/org-chart']").ClickAsync();
            await Assertions.Expect(employee).ToHaveURLAsync(new Regex("/org-chart$"));
            await RoleAccessTests.AssertNoSidewaysScrollAsync(employee);

            // The top of the branch comes open; the next level comes closed until it is opened.
            var top = employee.Locator($".org-tree li:has(> details > summary:has-text('{topName}'))");
            var boss = employee.Locator($".org-tree summary:has-text('{bossName}')");
            await Assertions.Expect(top).ToHaveCountAsync(1);
            await Assertions.Expect(boss).ToBeVisibleAsync();
            await Assertions.Expect(employee.Locator($".org-tree summary:has-text('{reportName}'), .org-tree .org-card:has-text('{reportName}')")).Not.ToBeVisibleAsync();

            await boss.ClickAsync();
            var report = employee.Locator($".org-tree .org-card:has-text('{reportName}')");
            await Assertions.Expect(report).ToBeVisibleAsync();
            await Assertions.Expect(report).ToContainTextAsync("Analista");
            await Assertions.Expect(report.Locator("img.avatar")).ToBeVisibleAsync();
            await Assertions.Expect(boss.Locator("span.avatar")).ToBeVisibleAsync();
            await RoleAccessTests.AssertNoSidewaysScrollAsync(employee);

            // A search for the report opens the way down to them and marks them, and leaves the rest of the company out.
            await employee.Locator("#q").FillAsync(reportName);
            await employee.Locator("form[action='/org-chart'] button[type=submit]").ClickAsync();
            await Assertions.Expect(employee).ToHaveURLAsync(new Regex("/org-chart[?]q="));
            await Assertions.Expect(employee.Locator("mark.org-name")).ToHaveCountAsync(1);
            await Assertions.Expect(employee.Locator("mark.org-name")).ToContainTextAsync(reportName);
            await Assertions.Expect(employee.Locator($".org-tree summary:has-text('{bossName}')")).ToBeVisibleAsync();
            await Assertions.Expect(employee.Locator(".org-tree > li")).ToHaveCountAsync(1);
            await RoleAccessTests.AssertNoSidewaysScrollAsync(employee);

            // Nobody has this name.
            await employee.GotoAsync($"/org-chart?q=zz{key}");
            await Assertions.Expect(employee.Locator("body")).ToContainTextAsync("Nadie coincide");
            await Assertions.Expect(employee.Locator(".org-tree li")).ToHaveCountAsync(0);
        }, Phone);
    }
}

using System.Text;
using System.Text.RegularExpressions;

namespace CoreHr.E2E.Tests;

public sealed class EmployeeImportTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    private const string Submit = "form.sign-in-form button[type=submit]";

    // Employees are never deleted, so each run imports its own, with values no other run uses.
    [E2EFact]
    public Task Hr_downloads_the_template_and_imports_a_file_after_fixing_its_error() => browser.RunAsync(async page =>
    {
        await HrAccounts.InviteAndSignInAsync(browser, page);

        var key = Guid.NewGuid().ToString("N");
        var bossEmail = $"e2e-boss-{key}@andina.example";
        var email = $"e2e-{key}@andina.example";
        var found = page.Locator($".employee-list a:has-text('{key}')");

        // The file names what the company really has, as the form to register an employee offers it.
        await page.GotoAsync("/employees/new");
        var documentType = await FirstOptionAsync(page, "#documentTypeId");
        var position = await FirstOptionAsync(page, "#positionId");
        var department = await FirstOptionAsync(page, "#departmentId");

        await page.Locator("a[href='/employees/import']").ClickAsync();
        var download = await page.RunAndWaitForDownloadAsync(
            () => page.Locator("a[href='/employees/import/template']").ClickAsync());
        Assert.Equal("employees-template.csv", download.SuggestedFilename);
        var header = (await File.ReadAllTextAsync(await download.PathAsync())).Trim();
        Assert.StartsWith("first_name,last_name,", header);

        // The columns in the order of the template; the first employee reports to the second, further down the file.
        string Row(string lastName, string workEmail, string documentNumber, string managerEmail) =>
            string.Join(',', new[]
            {
                "Prueba", lastName, documentType, documentNumber, workEmail, "2026-04-15", position, department, managerEmail,
                "", "", "",
            }.Select(value => $"\"{value.Replace("\"", "\"\"")}\""));

        var boss = Row($"Jefe {key}", bossEmail, $"{key}-boss", "");

        await UploadAsync(page, header, Row($"E2E {key}", "not-an-email", key, bossEmail), boss);
        await Assertions.Expect(page.GetByText("No se importó nada.")).ToBeVisibleAsync();
        var errors = page.Locator(".error-table tbody tr");
        await Assertions.Expect(errors).ToHaveCountAsync(1);
        await Assertions.Expect(errors).ToContainTextAsync("work_email");

        // Not even the row that was right came in.
        await page.GotoAsync($"/employees?name={key}");
        await Assertions.Expect(page.GetByText("Ningún empleado coincide")).ToBeVisibleAsync();

        await page.GotoAsync("/employees/import");
        await UploadAsync(page, header, Row($"E2E {key}", email, key, bossEmail), boss);
        await Assertions.Expect(page.GetByText("Empleados importados: 2.")).ToBeVisibleAsync();

        // Reloading shows the result again: the file is not sent a second time, which would call both employees duplicates.
        await page.ReloadAsync();
        await Assertions.Expect(page.GetByText("Empleados importados: 2.")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator(".error-table")).ToHaveCountAsync(0);

        await page.GotoAsync($"/employees?name={key}");
        await Assertions.Expect(found).ToHaveCountAsync(2);
        // With the key too: it is random hexadecimal and can contain "e2e" by itself.
        await found.Filter(new LocatorFilterOptions { HasText = $"E2E {key}" }).ClickAsync();
        await Assertions.Expect(page.Locator("#managerEmail")).ToHaveValueAsync(bossEmail);
    });

    // The first option of each list only asks to choose.
    private static async Task<string> FirstOptionAsync(IPage page, string list) =>
        (await page.Locator($"{list} option").Nth(1).InnerTextAsync()).Trim();

    private static async Task UploadAsync(IPage page, params string[] lines)
    {
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/employees/import$"));
        await page.Locator("#file").SetInputFilesAsync(new FilePayload
        {
            Name = "employees.csv",
            MimeType = "text/csv",
            // With the byte order mark, as the template comes and a spreadsheet saves it.
            Buffer = [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(string.Join("\r\n", lines) + "\r\n")],
        });
        await page.Locator(Submit).ClickAsync();
    }
}

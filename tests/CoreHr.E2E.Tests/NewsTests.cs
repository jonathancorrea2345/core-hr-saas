using System.Text.RegularExpressions;

namespace CoreHr.E2E.Tests;

public sealed class NewsTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    private static readonly ViewportSize Phone = new() { Width = 390, Height = 844 };

    // A 1x1 PNG: the system checks the content of the file, not its name.
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    // Employees are never deleted, so the run registers its own, and its news has a title no other run uses.
    [E2EFact]
    public async Task The_admin_publishes_an_employee_reads_and_the_admin_edits_and_deletes()
    {
        var key = Guid.NewGuid().ToString("N");
        var employeeEmail = $"e2e-noticias-{key}@andina.example";
        var title = $"Noticia {key}";
        var edited = $"Noticia {key} editada";
        var link = $"https://forms.example.com/e2e-{key}";
        string newsPath = "";

        await InvitedAccounts.InviteAsync(browser, employeeEmail, "Employee");

        try
        {
            await browser.RunAsync(async admin =>
            {
                await admin.SignInAsync(DemoAccounts.CompanyAdmin, DemoAccounts.Password);
                await Assertions.Expect(admin).Not.ToHaveURLAsync(new Regex("/login"));

                await admin.GotoAsync("/news");
                await admin.Locator("a[href='/news/new']").ClickAsync();
                await admin.Locator("#title").FillAsync(title);
                await admin.Locator("#body").FillAsync($"Responde la encuesta en {link}\nGracias.");
                await admin.Locator("#image").SetInputFilesAsync(new FilePayload { Name = "foto.png", MimeType = "image/png", Buffer = Png });
                await admin.Locator("form.news-form button[type=submit]").ClickAsync();

                // The newest comes first, with its image.
                await Assertions.Expect(admin).ToHaveURLAsync(new Regex("/news[?]created=true"));
                var first = admin.Locator(".news-item").Filter(new() { Has = admin.Locator($"h2 a:text-is(\"{title}\")") });
                await Assertions.Expect(first).ToHaveCountAsync(1);
                await Assertions.Expect(first.Locator("img.news-thumbnail")).ToBeVisibleAsync();

                newsPath = (await first.Locator("h2 a").GetAttributeAsync("href"))!;
            });

            await browser.RunAsync(async employee =>
            {
                await InvitedAccounts.AcceptAndSignInAsync(employee, employeeEmail);

                await employee.GotoAsync("/news");
                await Assertions.Expect(employee.Locator("a[href='/news/new']")).ToHaveCountAsync(0);
                await AssertNoSidewaysScrollAsync(employee);

                await employee.Locator($".news-item h2 a[href='{newsPath}']").ClickAsync();
                await Assertions.Expect(employee.Locator("h1")).ToHaveTextAsync(title);

                // The picture really loads, and the address of the survey is a link that opens apart.
                var image = employee.Locator("img.news-image");
                await Assertions.Expect(image).ToBeVisibleAsync();
                Assert.True(await image.EvaluateAsync<bool>("img => img.complete && img.naturalWidth > 0"));
                var surveyLink = employee.Locator($".news-body a[href='{link}']");
                await Assertions.Expect(surveyLink).ToHaveAttributeAsync("target", "_blank");
                await AssertNoSidewaysScrollAsync(employee);

                // Nothing offers to change it, and the screens that change it are not theirs.
                await Assertions.Expect(employee.Locator($"a[href='{newsPath}/edit'], a[href='{newsPath}/delete']")).ToHaveCountAsync(0);
                await employee.GotoAsync($"{newsPath}/edit");
                await Assertions.Expect(employee).ToHaveURLAsync(new Regex("/not-found"));
                await employee.GotoAsync($"{newsPath}/delete");
                await Assertions.Expect(employee).ToHaveURLAsync(new Regex("/not-found"));
            }, Phone);

            await browser.RunAsync(async admin =>
            {
                await admin.SignInAsync(DemoAccounts.CompanyAdmin, DemoAccounts.Password);
                await Assertions.Expect(admin).Not.ToHaveURLAsync(new Regex("/login"));

                await admin.GotoAsync(newsPath);
                await admin.Locator("a[href$='/edit']").ClickAsync();
                await admin.Locator("#title").FillAsync(edited);
                await admin.Locator("form.news-form button[type=submit]").ClickAsync();
                await Assertions.Expect(admin).ToHaveURLAsync(new Regex("/news[?]saved=true"));
                await Assertions.Expect(admin.Locator($".news-item h2 a[href='{newsPath}']")).ToHaveTextAsync(edited);

                await admin.GotoAsync(newsPath);
                await admin.Locator("a[href$='/delete']").ClickAsync();
                await admin.Locator("form[action$='/delete'] button[type=submit]").ClickAsync();
                await Assertions.Expect(admin).ToHaveURLAsync(new Regex("/news[?]deleted=true"));
                await Assertions.Expect(admin.Locator($".news-item h2 a[href='{newsPath}']")).ToHaveCountAsync(0);
            });
        }
        finally
        {
            await CleanUpAsync(key);
        }
    }

    // A failed run must not leave its news published in the company everyone shares.
    private async Task CleanUpAsync(string key)
    {
        try
        {
            await browser.RunAsync(async admin =>
            {
                await admin.SignInAsync(DemoAccounts.CompanyAdmin, DemoAccounts.Password);
                await admin.GotoAsync("/news");
                var left = admin.Locator(".news-item h2 a").Filter(new() { HasText = key });
                while (await left.CountAsync() > 0)
                {
                    var href = await left.First.GetAttributeAsync("href");
                    await admin.GotoAsync($"{href}/delete");
                    await admin.Locator("form[action$='/delete'] button[type=submit]").ClickAsync();
                    await Assertions.Expect(admin).ToHaveURLAsync(new Regex("/news[?]deleted=true"));
                }
            });
        }
        catch (Exception exception)
        {
            // The cleanup must not hide why the test failed.
            Console.WriteLine($"The news of this run could not be removed: {exception.Message}");
        }
    }

    private static async Task AssertNoSidewaysScrollAsync(IPage page)
    {
        var excess = await page.EvaluateAsync<int>(
            "() => document.documentElement.scrollWidth - document.documentElement.clientWidth");

        Assert.True(excess <= 0, $"{page.Url} is {excess} px wider than the screen.");
    }
}

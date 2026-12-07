using System.Runtime.CompilerServices;

namespace CoreHr.E2E.Tests;

/// <summary>One Chromium per test class, started on first use so that skipped runs need no browser.</summary>
public sealed class BrowserFixture : IAsyncLifetime
{
    private static readonly string ScreenshotFolder = Path.Combine(AppContext.BaseDirectory, "screenshots");

    private IPlaywright? _playwright;
    private IBrowser? _browser;

    /// <summary>
    /// Runs the steps in a new browser context, with no session. If they fail, a screenshot is saved.
    /// </summary>
    public async Task RunAsync(
        Func<IPage, Task> steps,
        ViewportSize? viewport = null,
        [CallerMemberName] string name = "")
    {
        _playwright ??= await Playwright.CreateAsync();
        _browser ??= await _playwright.Chromium.LaunchAsync();

        await using var context = await _browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = Environment.GetEnvironmentVariable(E2EFactAttribute.BaseUrlVariable),
            // The Compose certificate is self-signed; only this test browser accepts it.
            IgnoreHTTPSErrors = true,
            ViewportSize = viewport ?? new ViewportSize { Width = 1280, Height = 720 }
        });
        var page = await context.NewPageAsync();

        try
        {
            await steps(page);
        }
        catch
        {
            await page.ScreenshotAsync(new PageScreenshotOptions
            {
                Path = Path.Combine(ScreenshotFolder, $"{name}-{Guid.NewGuid():N}.png"),
                FullPage = true
            });
            throw;
        }
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        _playwright?.Dispose();
    }
}

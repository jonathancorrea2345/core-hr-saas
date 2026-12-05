using CoreHr.Web.Components;
using CoreHr.Web.Localization;
using CoreHr.Web.Status;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");

builder.Services.AddHttpClient<ApiStatusClient>((services, client) =>
{
    var baseUrl = services.GetRequiredService<IConfiguration>()["Api:BaseUrl"]
        ?? throw new InvalidOperationException("Api:BaseUrl is not configured.");

    client.BaseAddress = new Uri(baseUrl);
    client.Timeout = TimeSpan.FromSeconds(5);
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseRequestLocalization(options => options
    .SetDefaultCulture(SupportedCultures.All[0])
    .AddSupportedCultures(SupportedCultures.All)
    .AddSupportedUICultures(SupportedCultures.All));

app.UseAntiforgery();

app.MapStaticAssets();
app.MapCultureSwitch();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

using CoreHr.Web.Authentication;
using CoreHr.Web.Components;
using CoreHr.Web.Employees;
using CoreHr.Web.Localization;
using CoreHr.Web.News;
using CoreHr.Web.Photos;
using CoreHr.Web.Status;
using Microsoft.AspNetCore.DataProtection;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.AddWebAuthentication();

// Persistent keys keep the sessions valid after a restart; without a path the framework default applies.
var keysPath = builder.Configuration["DataProtection:KeysPath"];
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("CoreHr.Web");
if (!string.IsNullOrWhiteSpace(keysPath))
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}
builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");

// Read at startup so a missing setting fails immediately, not on the first request.
var apiBaseUrl = builder.Configuration["Api:BaseUrl"];
if (string.IsNullOrWhiteSpace(apiBaseUrl))
{
    throw new InvalidOperationException("Api:BaseUrl is not configured.");
}

builder.Services.AddHttpClient<ApiAuthClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(5);
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient<ApiCompaniesClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(5);
});

// A file with a photo gets more time than a page, but nobody waits long for a download that never starts.
builder.Services.AddHttpClient<ApiPersonalDataClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(30);
});

// An import of a thousand employees takes longer than any other call.
builder.Services.AddHttpClient<ApiEmployeeImportClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(60);
});

builder.Services.AddHttpClient<ApiStatusClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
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

app.UseAuthentication();
app.UseResetPasswordReferrerPolicy();
app.UsePasswordChangeRedirect();
app.UseAuthorization();
app.UseEmployeeImportSizeLimit();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapCultureSwitch();
app.MapSignIn();
app.MapPhotos();
app.MapNewsImages();
app.MapNewsForms();
app.MapEmployeeImportTemplate();
app.MapPersonalDataDownloads();
app.MapPasswordChange();
app.MapPasswordRecovery();
app.MapCompanyStatusChanges();
app.MapUserInvitations();
app.MapUserAdministration();
app.MapDepartmentForms();
app.MapPositionForms();
app.MapDocumentTypeForms();
app.MapAcceptInvitation();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

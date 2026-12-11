using CoreHr.Api.Authentication;
using CoreHr.Api.Companies;
using CoreHr.Api.Users;
using CoreHr.Api.Departments;
using CoreHr.Api.DocumentTypes;
using CoreHr.Api.Employees;
using CoreHr.Api.News;
using CoreHr.Infrastructure.News;
using CoreHr.Infrastructure.Employees;
using CoreHr.Api.Positions;
using CoreHr.Domain.Accounts;
using CoreHr.Api.Health;
using CoreHr.Application.Tenancy;
using CoreHr.Infrastructure.Companies;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Demo;
using CoreHr.Infrastructure.Mail;
using CoreHr.Infrastructure.Organization;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

// Persistent keys keep the issued tokens valid after a restart; without a path the framework default applies.
var keysPath = builder.Configuration["DataProtection:KeysPath"];
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("CoreHr.Api");
if (!string.IsNullOrWhiteSpace(keysPath))
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

// One company per request: sign-in or the authenticated account sets it before any data is read.
builder.Services.AddScoped<MutableTenantContext>();
builder.Services.AddScoped<ITenantContext>(services => services.GetRequiredService<MutableTenantContext>());
var connectionString = builder.Configuration.GetConnectionString("CoreHr");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("ConnectionStrings:CoreHr is not configured.");
}

builder.Services.AddDbContext<CoreHrDbContext>(options => options.UseNpgsql(connectionString));

builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

builder.Services
    .AddIdentityCore<Account>(options =>
    {
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<CoreHrDbContext>()
    .AddPasswordRecovery(builder.Configuration)
    .AddUserInvitations()
    .AddUserAdministration();
builder.Services.AddSmtpMail(builder.Configuration);
builder.Services.AddScoped<AccountTenantLookup>();
builder.Services.AddScoped<SignInService>();
builder.Services.AddAuthentication(BearerTokenDefaults.AuthenticationScheme).AddBearerToken();
builder.Services.AddScoped<PlatformCompanies>();
builder.Services.AddScoped<CompanyRegistration>();
builder.Services.AddDepartmentAdministration();
builder.Services.AddPositionAdministration();
builder.Services.AddDocumentTypeAdministration();
builder.Services.AddEmployeeAdministration();
builder.Services.AddTeamQueries();
builder.Services.AddOwnProfile();
builder.Services.AddPersonalData();
builder.Services.AddOrgChartQueries();
builder.Services.AddEmployeePhotoReader();
builder.Services.AddNews();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(CompanyEndpoints.PlatformAdminPolicy, policy => policy.RequireRole(nameof(AccountRole.PlatformAdmin)));
    options.AddPolicy(CompanyConfigurationEndpoints.CompanyAdminPolicy, policy => policy.RequireRole(nameof(AccountRole.CompanyAdmin)));
    options.AddPolicy(DepartmentEndpoints.HrPolicy, policy => policy.RequireRole(nameof(AccountRole.Hr)));
    options.AddPolicy(TeamEndpoints.ManagerPolicy, policy => policy.RequireRole(nameof(AccountRole.Manager)));
    options.AddPolicy(OwnProfileEndpoints.EmployeePolicy, policy => policy.RequireRole(nameof(AccountRole.Employee)));
    options.AddPolicy(
        OrgChartEndpoints.CompanyAccountPolicy,
        policy => policy.RequireRole(nameof(AccountRole.CompanyAdmin), nameof(AccountRole.Hr), nameof(AccountRole.Manager), nameof(AccountRole.Employee)));
    options.AddPolicy(DocumentTypeEndpoints.ReaderPolicy, policy => policy.RequireRole(nameof(AccountRole.CompanyAdmin), nameof(AccountRole.Hr)));
});

var app = builder.Build();

var demoData = builder.Configuration.GetSection("DemoData").Get<DemoDataOptions>() ?? new DemoDataOptions();
if (demoData.Enabled)
{
    await DemoDataSeeder.SeedAsync(app.Services, demoData, app.Environment.IsDevelopment());
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseTenantFromToken();
app.UseAccountRevalidation();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapAuthentication();
app.MapCompanies();
app.MapCompanyConfiguration();
app.MapUsers();
app.MapDepartments();
app.MapPositions();
app.MapDocumentTypes();
app.MapEmployees();
app.MapEmployeeImport();
app.MapTeam();
app.MapOwnProfile();
app.MapPersonalData();
app.MapOrgChart();
app.MapEmployeePhotos();
app.MapNews();

app.Run();

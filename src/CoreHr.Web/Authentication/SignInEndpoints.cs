using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;

namespace CoreHr.Web.Authentication;

internal static class SignInEndpoints
{
    public const string CompanyClaim = "company";
    public const string MustChangePasswordClaim = "must_change_password";
    public const string HasEmployeeClaim = "has_employee";
    public const string PlatformAdminPolicy = "PlatformAdmin";
    public const string CompanyAdminPolicy = "CompanyAdmin";
    public const string HrPolicy = "Hr";
    public const string ManagerPolicy = "Manager";
    public const string EmployeePolicy = "Employee";
    public const string CompanyAccountPolicy = "CompanyAccount";
    internal const string AccessTokenName = "access_token";
    private const string AccountPath = "/account";

    public static IServiceCollection AddWebAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = ".CoreHr.Session";
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.LoginPath = "/login";
                options.ReturnUrlParameter = "returnUrl";
                // The session ends when the API token does, so the cookie is never extended.
                options.SlidingExpiration = false;
                options.Events.OnRedirectToAccessDenied = context =>
                {
                    // Another role gets the not-found page: no data, and no hint that the page exists.
                    context.Response.Redirect("/not-found");
                    return Task.CompletedTask;
                };
                options.Events.OnRedirectToLogin = context =>
                {
                    // A relative address, so it never depends on the Host header of the request.
                    context.Response.Redirect(new Uri(context.RedirectUri).PathAndQuery);
                    return Task.CompletedTask;
                };
            });
        // The roles are those of the API; the web only avoids showing pages that the API would refuse anyway.
        services.AddAuthorization(options =>
        {
            options.AddPolicy(PlatformAdminPolicy, policy => policy.RequireRole("PlatformAdmin"));
            options.AddPolicy(CompanyAdminPolicy, policy => policy.RequireRole("CompanyAdmin"));
            options.AddPolicy(HrPolicy, policy => policy.RequireRole("Hr"));
            options.AddPolicy(ManagerPolicy, policy => policy.RequireRole("Manager"));
            options.AddPolicy(EmployeePolicy, policy => policy.RequireRole("Employee"));
            options.AddPolicy(CompanyAccountPolicy, policy => policy.RequireRole("CompanyAdmin", "Hr", "Manager", "Employee"));
        });
        services.AddCascadingAuthenticationState();

        return services;
    }

    public static void MapSignIn(this IEndpointRouteBuilder endpoints)
    {
        // Form binding makes these endpoints validate the antiforgery token.
        endpoints.MapPost("/login", LoginAsync);
        endpoints.MapPost("/logout", LogoutAsync);
        endpoints.MapGet("/session-ended", SessionEndedAsync);
    }

    private static async Task<IResult> LoginAsync(
        [FromForm] string? email,
        [FromForm] string? password,
        [FromForm] string? returnUrl,
        ApiAuthClient api,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var target = IsLocal(returnUrl) ? returnUrl! : AccountPath;
        // Taken before calling the API, so the cookie never outlives the token it holds.
        var requestedAt = DateTimeOffset.UtcNow;

        var outcome = string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password)
            ? new SignInOutcome(SignInStatus.Rejected)
            : await api.SignInAsync(email.Trim(), password, cancellationToken);

        if (outcome.Status is not SignInStatus.SignedIn)
        {
            var error = outcome.Status is SignInStatus.Unavailable ? "unavailable" : "invalid";
            var suffix = target == AccountPath ? "" : $"&returnUrl={Uri.EscapeDataString(target)}";

            return Results.LocalRedirect($"/login?error={error}{suffix}");
        }

        var account = outcome.Account!;
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, account.Email),
            new(ClaimTypes.Email, account.Email),
            new(ClaimTypes.Role, account.Role),
        };
        if (account.CompanyName is not null)
        {
            claims.Add(new Claim(CompanyClaim, account.CompanyName));
        }

        if (account.MustChangePassword)
        {
            claims.Add(new Claim(MustChangePasswordClaim, "true"));
        }

        if (account.HasEmployee)
        {
            claims.Add(new Claim(HasEmployeeClaim, "true"));
        }

        var properties = new AuthenticationProperties { IsPersistent = false, ExpiresUtc = requestedAt + outcome.Lifetime };
        // The token stays inside the encrypted cookie, out of reach of scripts.
        properties.StoreTokens([new AuthenticationToken { Name = AccessTokenName, Value = outcome.AccessToken! }]);

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
        await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal, properties);

        return Results.LocalRedirect(target);
    }

    // The unused form parameter is what makes the endpoint validate the antiforgery token.
    private static async Task<IResult> LogoutAsync([FromForm] string? unused, HttpContext context)
    {
        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        return Results.LocalRedirect("/login");
    }

    // The API no longer accepts the session. This only clears the cookie of whoever asks, so a plain GET is enough.
    private static async Task SessionEndedAsync(HttpContext context)
    {
        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        context.Response.Redirect("/login?error=session-ended");
    }

    // Rejects absolute and protocol-relative addresses, so signing in cannot redirect to another site.
    // It also rejects the sign-in endpoints themselves, which are not pages to land on.
    private static bool IsLocal(string? uri) =>
        !string.IsNullOrEmpty(uri) && uri.StartsWith('/') &&
        !uri.StartsWith("//", StringComparison.Ordinal) && !uri.StartsWith("/\\", StringComparison.Ordinal) &&
        !uri.Any(char.IsControl) &&
        !IsPath(uri, "/login") && !IsPath(uri, "/logout") && !IsPath(uri, "/session-ended");

    private static bool IsPath(string uri, string path) =>
        uri.StartsWith(path, StringComparison.OrdinalIgnoreCase) &&
        (uri.Length == path.Length || uri[path.Length] is '?' or '#' or '/');
}

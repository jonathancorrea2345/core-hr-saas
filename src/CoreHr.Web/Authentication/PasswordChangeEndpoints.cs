using System.Security.Claims;
using CoreHr.Contracts.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;

namespace CoreHr.Web.Authentication;

/// <summary>
/// An account whose password was defined by someone else has to replace it before it uses anything else.
/// The API enforces it; the web only takes the person to the right page.
/// </summary>
internal static class PasswordChangeEndpoints
{
    private const string ChangePath = "/change-password";

    // What a person still pending can reach: the change page, signing out, the language and the framework itself.
    private static readonly string[] ReachablePrefixes =
        [ChangePath, "/logout", "/culture", "/session-ended", "/_framework", "/_blazor", "/_content"];

    public static IApplicationBuilder UsePasswordChangeRedirect(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (context.User.HasClaim(SignInEndpoints.MustChangePasswordClaim, "true")
                && HttpMethods.IsGet(context.Request.Method)
                && !IsReachable(context.Request.Path))
            {
                context.Response.Redirect(ChangePath);
                return;
            }

            await next();
        });

    public static void MapPasswordChange(this IEndpointRouteBuilder endpoints) =>
        // Form binding makes this endpoint validate the antiforgery token.
        endpoints.MapPost(ChangePath, ChangeAsync).RequireAuthorization();

    private static async Task<IResult> ChangeAsync(
        [FromForm] string? currentPassword,
        [FromForm] string? newPassword,
        ApiCompaniesClient api,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(currentPassword) || string.IsNullOrEmpty(newPassword))
        {
            return Results.LocalRedirect($"{ChangePath}?error=rejected");
        }

        var result = await api.ChangePasswordAsync(currentPassword, newPassword, cancellationToken);

        switch (result.Status)
        {
            case ApiStatus.Success:
                await RenewSessionAsync(context, result.Value!);
                return Results.LocalRedirect($"{ChangePath}?changed=true");
            case ApiStatus.Rejected:
                return Results.LocalRedirect($"{ChangePath}?error=rejected");
            case ApiStatus.SessionRejected:
                return Results.LocalRedirect("/session-ended");
            default:
                return Results.LocalRedirect($"{ChangePath}?error=unavailable");
        }
    }

    // The same session with the token the API answered, which lives as long as that token does, and without the mark
    // of the pending password: the API ended the old token with the change, and the person must not sign in again.
    private static async Task RenewSessionAsync(HttpContext context, AccessTokenResponse token)
    {
        var scheme = CookieAuthenticationDefaults.AuthenticationScheme;
        var current = await context.AuthenticateAsync(scheme);
        var claims = current.Principal!.Claims.Where(claim => claim.Type != SignInEndpoints.MustChangePasswordClaim);

        var properties = current.Properties!;
        // Replaces the token whether or not the cookie still held one, so the session never keeps the token the API ended.
        properties.StoreTokens([new AuthenticationToken { Name = SignInEndpoints.AccessTokenName, Value = token.AccessToken }]);
        properties.IssuedUtc = DateTimeOffset.UtcNow;
        properties.ExpiresUtc = DateTimeOffset.UtcNow.AddSeconds(token.ExpiresIn);

        await context.SignInAsync(scheme, new ClaimsPrincipal(new ClaimsIdentity(claims, scheme)), properties);
    }

    private static bool IsReachable(PathString path) =>
        // A path with an extension is a file, such as the style sheet.
        Path.HasExtension(path.Value)
        || ReachablePrefixes.Any(prefix =>
            path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase));
}

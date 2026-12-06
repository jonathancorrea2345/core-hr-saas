using Microsoft.AspNetCore.Mvc;

namespace CoreHr.Web.Authentication;

internal static class PasswordRecoveryEndpoints
{
    private const string ForgotPath = "/forgot-password";
    private const string ResetPath = "/reset-password";

    // The address of the reset and invitation pages holds the code of the link: the browser must not hand it to other sites.
    public static IApplicationBuilder UseResetPasswordReferrerPolicy(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(ResetPath, StringComparison.OrdinalIgnoreCase)
                || context.Request.Path.StartsWithSegments(AcceptInvitationEndpoints.AcceptPath, StringComparison.OrdinalIgnoreCase))
            {
                context.Response.Headers["Referrer-Policy"] = "no-referrer";
            }

            await next();
        });

    public static void MapPasswordRecovery(this IEndpointRouteBuilder endpoints)
    {
        // Form binding makes these endpoints validate the antiforgery token.
        endpoints.MapPost(ForgotPath, RequestAsync);
        endpoints.MapPost(ResetPath, ResetAsync);
    }

    private static async Task<IResult> RequestAsync(
        [FromForm] string? email, ApiAuthClient api, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return Results.LocalRedirect($"{ForgotPath}?error=rejected");
        }

        var outcome = await api.RequestRecoveryAsync(email.Trim(), cancellationToken);

        return Results.LocalRedirect(outcome.Status switch
        {
            // The same notice whether or not the account exists: the API answers the same.
            RecoveryStatus.Done => $"{ForgotPath}?sent=true",
            RecoveryStatus.Unavailable => $"{ForgotPath}?error=unavailable",
            _ => $"{ForgotPath}?error=rejected",
        });
    }

    private static async Task<IResult> ResetAsync(
        [FromForm] string? email,
        [FromForm] string? token,
        [FromForm] string? newPassword,
        ApiAuthClient api,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
        {
            return Results.LocalRedirect($"{ResetPath}?error=invalid-link");
        }

        email = email.Trim();

        // The form comes back with the same link, never with the password.
        var link = $"{ResetPath}?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}";
        if (string.IsNullOrEmpty(newPassword))
        {
            return Results.LocalRedirect($"{link}&error=rejected");
        }

        var outcome = await api.ResetPasswordAsync(email, token, newPassword, cancellationToken);

        return outcome.Status switch
        {
            RecoveryStatus.Done => Results.LocalRedirect("/login?reset=true"),
            RecoveryStatus.InvalidLink => Results.LocalRedirect($"{ResetPath}?error=invalid-link"),
            RecoveryStatus.Unavailable => Results.LocalRedirect($"{link}&error=unavailable"),
            _ => Results.LocalRedirect(
                $"{link}&error=rejected" + (string.IsNullOrWhiteSpace(outcome.Reason) ? "" : $"&reason={Uri.EscapeDataString(outcome.Reason)}")),
        };
    }
}

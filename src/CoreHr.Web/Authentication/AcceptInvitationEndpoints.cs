using Microsoft.AspNetCore.Mvc;

namespace CoreHr.Web.Authentication;

/// <summary>The form of the page where an invited person defines their password. The rules live in the API.</summary>
internal static class AcceptInvitationEndpoints
{
    public const string AcceptPath = "/accept-invitation";

    public static void MapAcceptInvitation(this IEndpointRouteBuilder endpoints) =>
        // Form binding makes this endpoint validate the antiforgery token.
        endpoints.MapPost(AcceptPath, AcceptAsync);

    private static async Task<IResult> AcceptAsync(
        [FromForm] string? email,
        [FromForm] string? token,
        [FromForm] string? newPassword,
        ApiAuthClient api,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
        {
            return Results.LocalRedirect($"{AcceptPath}?error=invalid-link");
        }

        email = email.Trim();

        // The form comes back with the same link, never with the password.
        var link = $"{AcceptPath}?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}";
        if (string.IsNullOrEmpty(newPassword))
        {
            return Results.LocalRedirect($"{link}&error=rejected");
        }

        var outcome = await api.AcceptInvitationAsync(email, token, newPassword, cancellationToken);

        return outcome.Status switch
        {
            RecoveryStatus.Done => Results.LocalRedirect("/login?accepted=true"),
            RecoveryStatus.InvalidLink => Results.LocalRedirect($"{AcceptPath}?error=invalid-link"),
            RecoveryStatus.Unavailable => Results.LocalRedirect($"{link}&error=unavailable"),
            _ => Results.LocalRedirect(
                $"{link}&error=rejected" + (string.IsNullOrWhiteSpace(outcome.Reason) ? "" : $"&reason={Uri.EscapeDataString(outcome.Reason)}")),
        };
    }
}

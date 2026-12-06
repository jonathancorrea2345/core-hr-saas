using Microsoft.AspNetCore.Mvc;

namespace CoreHr.Web.Authentication;

/// <summary>The forms of the users page: invite a person and resend an invitation. The rules live in the API.</summary>
internal static class UserInvitationEndpoints
{
    private const string ListPath = "/users";

    public static void MapUserInvitations(this IEndpointRouteBuilder endpoints)
    {
        // Form binding makes these endpoints validate the antiforgery token.
        endpoints.MapPost("/users/invite", InviteAsync).RequireAuthorization(SignInEndpoints.CompanyAdminPolicy);
        endpoints.MapPost("/users/{userId:guid}/resend",
                (Guid userId, IFormCollection form, ApiCompaniesClient api, CancellationToken cancellationToken) =>
                    ResendAsync(userId, api, cancellationToken))
            .RequireAuthorization(SignInEndpoints.CompanyAdminPolicy);
    }

    private static async Task<IResult> InviteAsync(
        [FromForm] string? email, [FromForm] string? role, ApiCompaniesClient api, CancellationToken cancellationToken)
    {
        email = email?.Trim() ?? "";
        role ??= "";

        // What was typed comes back with the form, so a mistake does not mean typing it all again.
        var typed = $"&email={Uri.EscapeDataString(email)}&role={Uri.EscapeDataString(role)}";
        if (email.Length == 0)
        {
            return Results.LocalRedirect($"{ListPath}?error=rejected{typed}");
        }

        var result = await api.InviteUserAsync(email, role, cancellationToken);

        return result.Status switch
        {
            ApiStatus.Success => Results.LocalRedirect($"{ListPath}?invited=true"),
            ApiStatus.Rejected => Results.LocalRedirect($"{ListPath}?error=rejected{typed}"),
            ApiStatus.MailFailed => Results.LocalRedirect($"{ListPath}?error=mail-failed"),
            _ => Fail(result.Status, typed),
        };
    }

    private static async Task<IResult> ResendAsync(Guid userId, ApiCompaniesClient api, CancellationToken cancellationToken)
    {
        var result = await api.ResendInvitationAsync(userId, cancellationToken);

        return result.Status switch
        {
            ApiStatus.Success => Results.LocalRedirect($"{ListPath}?resent=true"),
            ApiStatus.NotFound => Results.LocalRedirect($"{ListPath}?error=not-found"),
            ApiStatus.Rejected => Results.LocalRedirect($"{ListPath}?error=already-active"),
            ApiStatus.MailFailed => Results.LocalRedirect($"{ListPath}?error=mail-failed"),
            _ => Fail(result.Status, ""),
        };
    }

    private static IResult Fail(ApiStatus status, string typed) => status switch
    {
        ApiStatus.SessionRejected => Results.LocalRedirect("/session-ended"),
        ApiStatus.PasswordChangePending => Results.LocalRedirect("/change-password"),
        ApiStatus.Forbidden => Results.LocalRedirect("/not-found"),
        _ => Results.LocalRedirect($"{ListPath}?error=unavailable{typed}"),
    };
}

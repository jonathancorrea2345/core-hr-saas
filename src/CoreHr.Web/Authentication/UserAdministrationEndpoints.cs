using CoreHr.Contracts.Users;
using Microsoft.AspNetCore.Mvc;

namespace CoreHr.Web.Authentication;

/// <summary>The forms of the users page that change an account: its role and its deactivation. The rules live in the API.</summary>
internal static class UserAdministrationEndpoints
{
    private const string ListPath = "/users";

    public static void MapUserAdministration(this IEndpointRouteBuilder endpoints)
    {
        // Form binding makes these endpoints validate the antiforgery token.
        endpoints.MapPost("/users/{userId:guid}/role", ChangeRoleAsync).RequireAuthorization(SignInEndpoints.CompanyAdminPolicy);
        endpoints.MapPost("/users/{userId:guid}/deactivate",
                (Guid userId, IFormCollection form, ApiCompaniesClient api, CancellationToken cancellationToken) =>
                    DeactivateAsync(userId, api, cancellationToken))
            .RequireAuthorization(SignInEndpoints.CompanyAdminPolicy);
    }

    private static async Task<IResult> ChangeRoleAsync(
        Guid userId, [FromForm] string? role, ApiCompaniesClient api, CancellationToken cancellationToken) =>
        Answer(await api.ChangeUserRoleAsync(userId, role ?? "", cancellationToken), "roleChanged", "role-rejected");

    private static async Task<IResult> DeactivateAsync(Guid userId, ApiCompaniesClient api, CancellationToken cancellationToken) =>
        Answer(await api.DeactivateUserAsync(userId, cancellationToken), "deactivated", "rejected");

    // After the change that ends the session of the very account that made it, the next page asks the API and learns so.
    private static IResult Answer(ApiResult result, string done, string rejected) =>
        result.Status switch
        {
            ApiStatus.Success => Results.LocalRedirect($"{ListPath}?{done}=true"),
            ApiStatus.NotFound => Results.LocalRedirect($"{ListPath}?error=not-found"),
            ApiStatus.Rejected => Results.LocalRedirect($"{ListPath}?error={ReasonOf(result.Problem, rejected)}"),
            ApiStatus.SessionRejected => Results.LocalRedirect("/session-ended"),
            ApiStatus.PasswordChangePending => Results.LocalRedirect("/change-password"),
            ApiStatus.Forbidden => Results.LocalRedirect("/not-found"),
            _ => Results.LocalRedirect($"{ListPath}?error=unavailable"),
        };

    // The conflicts the person can act on are told apart by the title the API gives them.
    private static string ReasonOf(string? problem, string rejected) =>
        problem switch
        {
            UserProblem.LastCompanyAdminTitle => "last-admin",
            UserProblem.DeactivatedTitle => "deactivated",
            _ => rejected,
        };
}

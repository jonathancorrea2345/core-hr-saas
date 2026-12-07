using CoreHr.Contracts.Positions;
using Microsoft.AspNetCore.Mvc;

namespace CoreHr.Web.Authentication;

/// <summary>The forms of the positions page: create, rename and delete. The rules live in the API.</summary>
internal static class PositionFormEndpoints
{
    private const string ListPath = "/positions";

    public static void MapPositionForms(this IEndpointRouteBuilder endpoints)
    {
        // Form binding makes these endpoints validate the antiforgery token.
        endpoints.MapPost("/positions/create", CreateAsync).RequireAuthorization(SignInEndpoints.HrPolicy);
        endpoints.MapPost("/positions/{id:guid}/rename", RenameAsync).RequireAuthorization(SignInEndpoints.HrPolicy);
        endpoints.MapPost("/positions/{id:guid}/delete",
                (Guid id, IFormCollection form, ApiCompaniesClient api, CancellationToken cancellationToken) =>
                    DeleteAsync(id, api, cancellationToken))
            .RequireAuthorization(SignInEndpoints.HrPolicy);
    }

    private static async Task<IResult> CreateAsync(
        [FromForm] string? name, ApiCompaniesClient api, CancellationToken cancellationToken) =>
        Answer(await api.CreatePositionAsync(name ?? "", cancellationToken), "created");

    private static async Task<IResult> RenameAsync(
        Guid id, [FromForm] string? name, ApiCompaniesClient api, CancellationToken cancellationToken) =>
        Answer(await api.RenamePositionAsync(id, name ?? "", cancellationToken), "renamed");

    private static async Task<IResult> DeleteAsync(Guid id, ApiCompaniesClient api, CancellationToken cancellationToken) =>
        Answer(await api.DeletePositionAsync(id, cancellationToken), "deleted");

    private static IResult Answer(ApiResult result, string done) =>
        result.Status switch
        {
            ApiStatus.Success => Results.LocalRedirect($"{ListPath}?{done}=true"),
            ApiStatus.NotFound => Results.LocalRedirect($"{ListPath}?error=not-found"),
            ApiStatus.Rejected => Results.LocalRedirect($"{ListPath}?error={ReasonOf(result.Problem)}"),
            ApiStatus.SessionRejected => Results.LocalRedirect("/session-ended"),
            ApiStatus.PasswordChangePending => Results.LocalRedirect("/change-password"),
            ApiStatus.Forbidden => Results.LocalRedirect("/not-found"),
            _ => Results.LocalRedirect($"{ListPath}?error=unavailable"),
        };

    // The reasons the person can act on are told apart by the title the API gives them.
    private static string ReasonOf(string? problem) =>
        problem switch
        {
            PositionProblem.DuplicateNameTitle => "duplicate-name",
            PositionProblem.InUseTitle => "in-use",
            PositionProblem.InvalidNameTitle => "invalid-name",
            _ => "rejected",
        };
}

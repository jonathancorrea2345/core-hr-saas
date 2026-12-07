using CoreHr.Contracts.Departments;
using Microsoft.AspNetCore.Mvc;

namespace CoreHr.Web.Authentication;

/// <summary>The forms of the departments page: create, rename and move, and delete. The rules live in the API.</summary>
internal static class DepartmentFormEndpoints
{
    private const string ListPath = "/departments";

    public static void MapDepartmentForms(this IEndpointRouteBuilder endpoints)
    {
        // Form binding makes these endpoints validate the antiforgery token.
        endpoints.MapPost("/departments/create", CreateAsync).RequireAuthorization(SignInEndpoints.HrPolicy);
        endpoints.MapPost("/departments/{id:guid}/update", UpdateAsync).RequireAuthorization(SignInEndpoints.HrPolicy);
        endpoints.MapPost("/departments/{id:guid}/delete",
                (Guid id, IFormCollection form, ApiCompaniesClient api, CancellationToken cancellationToken) =>
                    DeleteAsync(id, api, cancellationToken))
            .RequireAuthorization(SignInEndpoints.HrPolicy);
    }

    private static async Task<IResult> CreateAsync(
        [FromForm] string? name, [FromForm] string? parentId, ApiCompaniesClient api, CancellationToken cancellationToken)
    {
        if (!TryParent(parentId, out var parent))
        {
            return Results.LocalRedirect($"{ListPath}?error=parent-not-found");
        }

        return Answer(await api.CreateDepartmentAsync(name ?? "", parent, cancellationToken), "created");
    }

    private static async Task<IResult> UpdateAsync(
        Guid id, [FromForm] string? name, [FromForm] string? parentId, ApiCompaniesClient api, CancellationToken cancellationToken)
    {
        if (!TryParent(parentId, out var parent))
        {
            return Results.LocalRedirect($"{ListPath}?error=parent-not-found");
        }

        return Answer(await api.UpdateDepartmentAsync(id, name ?? "", parent, cancellationToken), "updated");
    }

    private static async Task<IResult> DeleteAsync(Guid id, ApiCompaniesClient api, CancellationToken cancellationToken) =>
        Answer(await api.DeleteDepartmentAsync(id, cancellationToken), "deleted");

    // An empty choice means the top level; anything else must be an id, and a value that is not one cannot exist.
    private static bool TryParent(string? value, out Guid? parent)
    {
        parent = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!Guid.TryParse(value, out var id))
        {
            return false;
        }

        parent = id;

        return true;
    }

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

    // The conflicts the person can act on are told apart by the title the API gives them.
    private static string ReasonOf(string? problem) =>
        problem switch
        {
            DepartmentProblem.DuplicateNameTitle => "duplicate-name",
            DepartmentProblem.InUseTitle => "in-use",
            DepartmentProblem.CycleTitle => "cycle",
            DepartmentProblem.HasChildrenTitle => "has-children",
            DepartmentProblem.InvalidNameTitle => "invalid-name",
            DepartmentProblem.ParentNotFoundTitle => "parent-not-found",
            _ => "rejected",
        };
}

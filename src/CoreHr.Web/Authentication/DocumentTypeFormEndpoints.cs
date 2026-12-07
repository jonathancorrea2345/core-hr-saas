using CoreHr.Contracts.DocumentTypes;
using Microsoft.AspNetCore.Mvc;

namespace CoreHr.Web.Authentication;

/// <summary>The forms of the document types page: create, rename and delete. The rules live in the API.</summary>
internal static class DocumentTypeFormEndpoints
{
    private const string ListPath = "/company/document-types";

    public static void MapDocumentTypeForms(this IEndpointRouteBuilder endpoints)
    {
        // Form binding makes these endpoints validate the antiforgery token.
        endpoints.MapPost($"{ListPath}/create", CreateAsync).RequireAuthorization(SignInEndpoints.CompanyAdminPolicy);
        endpoints.MapPost($"{ListPath}/{{id:guid}}/rename", RenameAsync).RequireAuthorization(SignInEndpoints.CompanyAdminPolicy);
        endpoints.MapPost($"{ListPath}/{{id:guid}}/delete",
                (Guid id, IFormCollection form, ApiCompaniesClient api, CancellationToken cancellationToken) =>
                    DeleteAsync(id, api, cancellationToken))
            .RequireAuthorization(SignInEndpoints.CompanyAdminPolicy);
    }

    private static async Task<IResult> CreateAsync(
        [FromForm] string? name, ApiCompaniesClient api, CancellationToken cancellationToken) =>
        Answer(await api.CreateDocumentTypeAsync(name ?? "", cancellationToken), "created");

    private static async Task<IResult> RenameAsync(
        Guid id, [FromForm] string? name, ApiCompaniesClient api, CancellationToken cancellationToken) =>
        Answer(await api.RenameDocumentTypeAsync(id, name ?? "", cancellationToken), "renamed");

    private static async Task<IResult> DeleteAsync(Guid id, ApiCompaniesClient api, CancellationToken cancellationToken) =>
        Answer(await api.DeleteDocumentTypeAsync(id, cancellationToken), "deleted");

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
            DocumentTypeProblem.DuplicateNameTitle => "duplicate-name",
            DocumentTypeProblem.InUseTitle => "in-use",
            DocumentTypeProblem.InvalidNameTitle => "invalid-name",
            _ => "rejected",
        };
}

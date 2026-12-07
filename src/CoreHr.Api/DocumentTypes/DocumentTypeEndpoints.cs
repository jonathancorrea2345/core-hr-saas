using System.Security.Claims;
using CoreHr.Api.Companies;
using CoreHr.Contracts.DocumentTypes;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Organization;

namespace CoreHr.Api.DocumentTypes;

/// <summary>
/// The identity document types of a company: the Company Admin keeps them and HR reads them. The company comes from
/// the signed-in account, never from the request.
/// </summary>
internal static class DocumentTypeEndpoints
{
    public const string ReaderPolicy = "DocumentTypeReader";

    public static void MapDocumentTypes(this IEndpointRouteBuilder app)
    {
        var types = app.MapGroup("/identity-document-types");

        types.MapGet("/", ListAsync).RequireAuthorization(ReaderPolicy);
        types.MapPost("/", CreateAsync).RequireAuthorization(CompanyConfigurationEndpoints.CompanyAdminPolicy);
        types.MapPut("/{id:guid}", RenameAsync).RequireAuthorization(CompanyConfigurationEndpoints.CompanyAdminPolicy);
        types.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(CompanyConfigurationEndpoints.CompanyAdminPolicy);
    }

    private static async Task<IResult> ListAsync(DocumentTypeAdministration administration, CancellationToken cancellationToken) =>
        Results.Ok((await administration.ListAsync(cancellationToken)).Select(ToResponse));

    private static async Task<IResult> CreateAsync(
        DocumentTypeRequest request,
        ClaimsPrincipal user,
        DocumentTypeAdministration administration,
        CancellationToken cancellationToken)
    {
        if (request is null || !IdentityDocumentType.IsValidName(request.Name))
        {
            return InvalidName();
        }

        var result = await administration.CreateAsync(AccountId(user), request.Name, cancellationToken);

        // No Location header: there is no GET by id to point to.
        return result.Status == DocumentTypeStatus.Done
            ? Results.Json(ToResponse(result.Type!), statusCode: StatusCodes.Status201Created)
            : Answer(result.Status);
    }

    private static async Task<IResult> RenameAsync(
        Guid id,
        DocumentTypeRequest request,
        ClaimsPrincipal user,
        DocumentTypeAdministration administration,
        CancellationToken cancellationToken)
    {
        if (request is null || !IdentityDocumentType.IsValidName(request.Name))
        {
            return InvalidName();
        }

        return Answer(await administration.RenameAsync(AccountId(user), id, request.Name, cancellationToken));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id, ClaimsPrincipal user, DocumentTypeAdministration administration, CancellationToken cancellationToken) =>
        Answer(await administration.DeleteAsync(AccountId(user), id, cancellationToken));

    private static Guid AccountId(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private static DocumentTypeResponse ToResponse(IdentityDocumentType type) => new(type.Id, type.Name);

    private static IResult InvalidName() =>
        Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: DocumentTypeProblem.InvalidNameTitle);

    private static IResult Answer(DocumentTypeStatus status) =>
        status switch
        {
            DocumentTypeStatus.Done => Results.NoContent(),
            DocumentTypeStatus.InUse => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: DocumentTypeProblem.InUseTitle),
            DocumentTypeStatus.DuplicateName => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: DocumentTypeProblem.DuplicateNameTitle),
            // The same answer for a type of another company and for one that does not exist.
            _ => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: DocumentTypeProblem.NotFoundTitle),
        };
}

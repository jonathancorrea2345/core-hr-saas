using System.Security.Claims;
using CoreHr.Contracts.Companies;
using CoreHr.Infrastructure.Companies;

namespace CoreHr.Api.Companies;

internal static class CompanyEndpoints
{
    public const string PlatformAdminPolicy = "PlatformAdmin";

    public static void MapCompanies(this IEndpointRouteBuilder app)
    {
        // The company never comes from the request: these endpoints act across companies, so only the
        // Platform Admin reaches them, and the account that acts is always the one in the token.
        var companies = app.MapGroup("/companies").RequireAuthorization(PlatformAdminPolicy);

        companies.MapGet("/", ListAsync);
        companies.MapPost("/", RegisterAsync);
        companies.MapPost("/{companyId:guid}/suspend", SuspendAsync);
        companies.MapPost("/{companyId:guid}/reactivate", ReactivateAsync);
    }

    private static async Task<IResult> ListAsync(PlatformCompanies platform, CancellationToken cancellationToken) =>
        Results.Ok((await platform.ListAsync(cancellationToken)).Select(ToResponse));

    private static async Task<IResult> RegisterAsync(
        RegisterCompanyRequest request,
        CompanyRegistration registration,
        CancellationToken cancellationToken)
    {
        var result = await registration.RegisterAsync(
            new RegisterCompany(
                request.Identifier,
                request.Name,
                request.TimeZone,
                request.DefaultLanguage,
                request.AdminEmail,
                request.AdminPassword),
            cancellationToken);

        return result.Status switch
        {
            RegistrationStatus.Registered => Results.Created($"/companies/{result.Company!.Id}", ToResponse(result.Company)),
            RegistrationStatus.DuplicateIdentifier => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: "A company with this identifier already exists."),
            RegistrationStatus.DuplicateEmail => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: "An account with this email already exists."),
            _ => Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "The company could not be registered.",
                detail: result.Problem),
        };
    }

    private static async Task<IResult> SuspendAsync(
        Guid companyId,
        ClaimsPrincipal user,
        PlatformCompanies platform,
        CancellationToken cancellationToken) =>
        ToResult(await platform.SuspendAsync(companyId, AccountIdOf(user), cancellationToken));

    private static async Task<IResult> ReactivateAsync(
        Guid companyId,
        ClaimsPrincipal user,
        PlatformCompanies platform,
        CancellationToken cancellationToken) =>
        ToResult(await platform.ReactivateAsync(companyId, AccountIdOf(user), cancellationToken));

    // Changing a status to the one it already has is not an error: the outcome is what the caller asked for.
    private static IResult ToResult(CompanyStatusChange change) =>
        change == CompanyStatusChange.NotFound
            ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "The company does not exist.")
            : Results.NoContent();

    private static Guid AccountIdOf(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private static CompanyResponse ToResponse(PlatformCompany company) =>
        new(company.Id, company.Identifier, company.Name, company.Status, company.CreatedAt);
}

using Microsoft.AspNetCore.Http;

namespace CoreHr.Web.Authentication;

/// <summary>The forms of the companies page that change a company. The rules live in the API.</summary>
internal static class CompanyEndpoints
{
    private const string ListPath = "/companies";

    public static void MapCompanyStatusChanges(this IEndpointRouteBuilder endpoints)
    {
        // Reading the form makes these endpoints validate the antiforgery token; there is nothing in it to use.
        endpoints.MapPost("/companies/{companyId:guid}/suspend",
                (Guid companyId, IFormCollection form, ApiCompaniesClient api, CancellationToken cancellationToken) =>
                    ChangeAsync(api.SuspendCompanyAsync(companyId, cancellationToken)))
            .RequireAuthorization(SignInEndpoints.PlatformAdminPolicy);

        endpoints.MapPost("/companies/{companyId:guid}/reactivate",
                (Guid companyId, IFormCollection form, ApiCompaniesClient api, CancellationToken cancellationToken) =>
                    ChangeAsync(api.ReactivateCompanyAsync(companyId, cancellationToken)))
            .RequireAuthorization(SignInEndpoints.PlatformAdminPolicy);
    }

    private static async Task<IResult> ChangeAsync(Task<ApiResult> call)
    {
        var result = await call;

        return result.Status switch
        {
            ApiStatus.Success => Results.LocalRedirect($"{ListPath}?changed=true"),
            ApiStatus.NotFound => Results.LocalRedirect($"{ListPath}?error=not-found"),
            ApiStatus.Rejected => Results.LocalRedirect($"{ListPath}?error=rejected"),
            ApiStatus.SessionRejected => Results.LocalRedirect("/session-ended"),
            ApiStatus.PasswordChangePending => Results.LocalRedirect("/change-password"),
            ApiStatus.Forbidden => Results.LocalRedirect("/not-found"),
            _ => Results.LocalRedirect($"{ListPath}?error=unavailable"),
        };
    }
}

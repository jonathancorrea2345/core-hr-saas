using CoreHr.Web.Authentication;

namespace CoreHr.Web.Employees;

/// <summary>
/// The downloads of personal data. The browser only holds the cookie of the web, so the web asks the API for the file
/// with the token of the session and hands it on.
/// </summary>
internal static class PersonalDataEndpoints
{
    /// <summary>The value of the query that makes a screen say the download failed.</summary>
    public const string Failed = "data-export";

    public static void MapPersonalDataDownloads(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/employees/{id:guid}/data-export", async (
                Guid id, HttpContext context, ApiPersonalDataClient api, CancellationToken cancellationToken) =>
            Answer(context, await api.GetAsync(id, cancellationToken), $"/employees/{id}/edit?error={Failed}"))
            .RequireAuthorization(SignInEndpoints.HrPolicy);

        endpoints.MapGet("/me/data-export", async (
                HttpContext context, ApiPersonalDataClient api, CancellationToken cancellationToken) =>
            Answer(context, await api.GetOwnAsync(cancellationToken), $"/account?error={Failed}"))
            .RequireAuthorization(SignInEndpoints.CompanyAccountPolicy);
    }

    private static IResult Answer(HttpContext context, PersonalDataFile file, string onFailure)
    {
        switch (file.Status)
        {
            case ApiStatus.Success:
                // Personal data: neither the browser nor anything in between keeps a copy.
                context.Response.Headers.CacheControl = "no-store";
                return Results.File(file.Data!, "application/json", "personal-data.json");
            case ApiStatus.SessionRejected:
                return Results.LocalRedirect("/session-ended");
            case ApiStatus.PasswordChangePending:
                return Results.LocalRedirect("/change-password");
            case ApiStatus.Forbidden or ApiStatus.NotFound:
                return Results.LocalRedirect("/not-found");
            default:
                return Results.LocalRedirect(onFailure);
        }
    }
}

using CoreHr.Web.Authentication;

namespace CoreHr.Web.Employees;

/// <summary>
/// The template of the import. The browser only holds the cookie of the web, so the web asks the API for it with the
/// token of the session.
/// </summary>
internal static class EmployeeImportEndpoints
{
    public static void MapEmployeeImportTemplate(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/employees/import/template", TemplateAsync).RequireAuthorization(SignInEndpoints.HrPolicy);

    private static async Task<IResult> TemplateAsync(ApiEmployeeImportClient api, CancellationToken cancellationToken)
    {
        var template = await api.GetTemplateAsync(cancellationToken);

        return template.Status switch
        {
            ApiStatus.Success => Results.File(template.Data!, "text/csv; charset=utf-8", "employees-template.csv"),
            ApiStatus.SessionRejected => Results.LocalRedirect("/session-ended"),
            ApiStatus.PasswordChangePending => Results.LocalRedirect("/change-password"),
            ApiStatus.Forbidden => Results.LocalRedirect("/not-found"),
            _ => Results.StatusCode(StatusCodes.Status503ServiceUnavailable),
        };
    }
}

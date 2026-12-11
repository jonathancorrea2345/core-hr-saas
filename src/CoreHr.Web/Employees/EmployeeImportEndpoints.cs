using CoreHr.Contracts.Employees;
using CoreHr.Web.Authentication;

namespace CoreHr.Web.Employees;

/// <summary>
/// What the screen of the import needs besides the page. The browser only holds the cookie of the web, so the web asks
/// the API for the template with the token of the session.
/// </summary>
internal static class EmployeeImportEndpoints
{
    // Room for what a form adds around the file.
    private const int FormOverhead = 64 * 1024;

    /// <summary>
    /// Turns back an upload far over the limit before its body is read: the server would cut it before the page could
    /// say why. It goes after authorization, so only HR gets this answer.
    /// </summary>
    public static void UseEmployeeImportSizeLimit(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            if (HttpMethods.IsPost(context.Request.Method)
                && context.Request.Path.Equals("/employees/import", StringComparison.OrdinalIgnoreCase)
                && context.Request.ContentLength > EmployeeImportLimits.MaxBytes + FormOverhead)
            {
                context.Response.Redirect("/employees/import?error=too-large");
                return Task.CompletedTask;
            }

            return next(context);
        });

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
            // An empty error status would be shown as the page that was not found.
            _ => Results.LocalRedirect("/employees/import?error=unavailable"),
        };
    }
}

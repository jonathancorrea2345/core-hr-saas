using CoreHr.Contracts.Employees;
using CoreHr.Web.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace CoreHr.Web.Photos;

/// <summary>
/// The photos of the company. The browser only holds the cookie of the web, so the web asks the API for them with the
/// token of the session, and takes the picture of the employee who is signed in to the API as they send it.
/// </summary>
internal static class PhotoEndpoints
{
    public static void MapPhotos(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/photos/{id:guid}", ReadAsync).RequireAuthorization(SignInEndpoints.CompanyAccountPolicy);

        // The form parameters make these endpoints validate the antiforgery token.
        endpoints.MapPost("/me/photo", PutAsync).RequireAuthorization(SignInEndpoints.EmployeePolicy);
        endpoints.MapPost("/me/photo/remove", RemoveAsync).RequireAuthorization(SignInEndpoints.EmployeePolicy);
    }

    private static async Task<IResult> ReadAsync(Guid id, HttpContext context, ApiCompaniesClient api, CancellationToken cancellationToken)
    {
        var knownETag = context.Request.Headers.IfNoneMatch.ToString();
        return Serve(context, await api.GetPhotoAsync(id, string.IsNullOrEmpty(knownETag) ? null : knownETag, cancellationToken));
    }

    /// <summary>Gives a picture the API sent to the browser, or the answer that fits when there is none.</summary>
    internal static IResult Serve(HttpContext context, PhotoResult photo)
    {
        switch (photo.Status)
        {
            case ApiStatus.Success:
                break;
            case ApiStatus.NotFound:
                return Results.NotFound();
            case ApiStatus.Forbidden:
                return Results.LocalRedirect("/not-found");
            case ApiStatus.SessionRejected:
                return Results.LocalRedirect("/session-ended");
            default:
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        // Whatever is shown from here is the picture and nothing else: no guessed type, no script, no framing.
        var headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        headers.CacheControl = "private, no-cache";
        headers.ETag = photo.ETag;

        return photo.NotModified
            ? Results.StatusCode(StatusCodes.Status304NotModified)
            : Results.Bytes(photo.Data!, photo.ContentType);
    }

    private static async Task<IResult> PutAsync(
        [FromForm] IFormFile? photo, ApiCompaniesClient api, CancellationToken cancellationToken)
    {
        if (photo is null || photo.Length == 0)
        {
            return Back("missing");
        }

        // Refused here too, before it is sent on to the API; the form itself is already limited by the server.
        if (photo.Length > PhotoLimits.MaxBytes)
        {
            return Back("too-large");
        }

        using var buffer = new MemoryStream();
        await using (var content = photo.OpenReadStream())
        {
            await content.CopyToAsync(buffer, cancellationToken);
        }

        var result = await api.PutOwnPhotoAsync(buffer.ToArray(), cancellationToken);

        return Answer(result, "saved");
    }

    // The unused form parameter is what makes the endpoint validate the antiforgery token.
    private static async Task<IResult> RemoveAsync([FromForm] string? unused, ApiCompaniesClient api, CancellationToken cancellationToken) =>
        Answer(await api.RemoveOwnPhotoAsync(cancellationToken), "removed");

    private static IResult Answer(ApiResult result, string done) => result.Status switch
    {
        ApiStatus.Success => Back(done),
        ApiStatus.Rejected when result.Problem == EmployeeProblem.PhotoTooLargeTitle => Back("too-large"),
        ApiStatus.Rejected => Back("not-an-image"),
        ApiStatus.SessionRejected => Results.LocalRedirect("/session-ended"),
        ApiStatus.PasswordChangePending => Results.LocalRedirect("/change-password"),
        ApiStatus.Forbidden or ApiStatus.NotFound => Results.LocalRedirect("/not-found"),
        _ => Back("unavailable"),
    };

    private static IResult Back(string outcome) => Results.LocalRedirect($"/me?photo={outcome}");
}

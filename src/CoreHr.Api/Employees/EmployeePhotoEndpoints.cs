using CoreHr.Contracts.Employees;
using CoreHr.Infrastructure.Employees;

namespace CoreHr.Api.Employees;

/// <summary>The photo of a colleague. Any account of the company sees it; the company comes from the account.</summary>
internal static class EmployeePhotoEndpoints
{
    public static void MapEmployeePhotos(this IEndpointRouteBuilder app) =>
        app.MapGet("/employees/{id:guid}/photo", ReadAsync).RequireAuthorization(OrgChartEndpoints.CompanyAccountPolicy);

    private static async Task<IResult> ReadAsync(Guid id, HttpRequest request, EmployeePhotoReader reader, CancellationToken cancellationToken)
    {
        var knownETag = request.Headers.IfNoneMatch.ToString();
        var photo = await reader.ReadAsync(id, string.IsNullOrEmpty(knownETag) ? null : knownETag, cancellationToken);
        if (photo.Status == PhotoReadStatus.NotFound)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: EmployeeProblem.NotFoundTitle);
        }

        // The type is the one found in the content when the photo was kept, and the browser may not guess another.
        var headers = request.HttpContext.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers.CacheControl = "private, no-cache";
        headers.ETag = photo.ETag;

        return photo.Status == PhotoReadStatus.NotModified
            ? Results.StatusCode(StatusCodes.Status304NotModified)
            : Results.Bytes(photo.Data!, photo.ContentType);
    }
}

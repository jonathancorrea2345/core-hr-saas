using CoreHr.Web.Authentication;
using CoreHr.Web.Photos;

namespace CoreHr.Web.News;

/// <summary>
/// The image of a piece of news. The browser only holds the cookie of the web, so the web asks the API for it with the
/// token of the session and gives it back as it is, with the headers that keep it a picture and nothing else.
/// </summary>
internal static class NewsImageEndpoints
{
    public static void MapNewsImages(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/news/{id:guid}/image", ReadAsync).RequireAuthorization(SignInEndpoints.CompanyAccountPolicy);

    private static async Task<IResult> ReadAsync(Guid id, HttpContext context, ApiCompaniesClient api, CancellationToken cancellationToken)
    {
        var knownETag = context.Request.Headers.IfNoneMatch.ToString();

        return PhotoEndpoints.Serve(
            context, await api.GetNewsImageAsync(id, string.IsNullOrEmpty(knownETag) ? null : knownETag, cancellationToken));
    }
}

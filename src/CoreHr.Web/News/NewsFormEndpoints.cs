using CoreHr.Web.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace CoreHr.Web.News;

/// <summary>Deleting a piece of news, once the confirmation screen is accepted. The rules live in the API.</summary>
internal static class NewsFormEndpoints
{
    private const string ListPath = "/news";

    public static void MapNewsForms(this IEndpointRouteBuilder endpoints) =>
        // The form parameter makes this endpoint validate the antiforgery token.
        endpoints.MapPost("/news/{id:guid}/delete",
                async (Guid id, [FromForm] string? unused, ApiCompaniesClient api, CancellationToken cancellationToken) =>
                    Answer(await api.DeleteNewsAsync(id, cancellationToken)))
            .RequireAuthorization(SignInEndpoints.CompanyAdminPolicy);

    private static IResult Answer(ApiResult result) =>
        result.Status switch
        {
            ApiStatus.Success => Results.LocalRedirect($"{ListPath}?deleted=true"),
            // Someone else deleted it first: the list says so instead of failing.
            ApiStatus.NotFound => Results.LocalRedirect($"{ListPath}?error=not-found"),
            ApiStatus.SessionRejected => Results.LocalRedirect("/session-ended"),
            ApiStatus.PasswordChangePending => Results.LocalRedirect("/change-password"),
            ApiStatus.Forbidden => Results.LocalRedirect("/not-found"),
            _ => Results.LocalRedirect($"{ListPath}?error=unavailable"),
        };
}

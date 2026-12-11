using System.Security.Claims;
using CoreHr.Api.Companies;
using CoreHr.Api.Employees;
using CoreHr.Contracts.News;
using CoreHr.Domain.News;
using CoreHr.Infrastructure.Employees;
using CoreHr.Infrastructure.News;

namespace CoreHr.Api.News;

/// <summary>
/// The news of a company: its Company Admin writes them and every account of the company reads them. The company
/// comes from the signed-in account, never from the request.
/// </summary>
internal static class NewsEndpoints
{
    public static void MapNews(this IEndpointRouteBuilder app)
    {
        var news = app.MapGroup("/news");

        news.MapGet("/", ListAsync).RequireAuthorization(OrgChartEndpoints.CompanyAccountPolicy);
        news.MapGet("/{id:guid}", GetAsync).RequireAuthorization(OrgChartEndpoints.CompanyAccountPolicy);
        news.MapPost("/", CreateAsync).RequireAuthorization(CompanyConfigurationEndpoints.CompanyAdminPolicy);
        news.MapPut("/{id:guid}", EditAsync).RequireAuthorization(CompanyConfigurationEndpoints.CompanyAdminPolicy);
        news.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(CompanyConfigurationEndpoints.CompanyAdminPolicy);
        news.MapGet("/{id:guid}/image", ReadImageAsync).RequireAuthorization(OrgChartEndpoints.CompanyAccountPolicy);
        news.MapPut("/{id:guid}/image", ChangeImageAsync).RequireAuthorization(CompanyConfigurationEndpoints.CompanyAdminPolicy);
        news.MapDelete("/{id:guid}/image", RemoveImageAsync).RequireAuthorization(CompanyConfigurationEndpoints.CompanyAdminPolicy);
    }

    private static async Task<IResult> ListAsync(int? page, NewsQueries queries, CancellationToken cancellationToken)
    {
        // Capped so the number of rows to skip still fits.
        var number = Math.Clamp(page ?? 1, 1, int.MaxValue / NewsQueries.PageSize);
        var found = await queries.ListAsync(number, cancellationToken);

        return Results.Ok(new NewsListResponse(
            [.. found.Rows.Select(row => new NewsSummaryResponse(row.Id, row.Title, row.Excerpt, row.Truncated, row.CreatedAt, row.HasImage))],
            found.Total,
            number,
            NewsQueries.PageSize));
    }

    private static async Task<IResult> GetAsync(Guid id, NewsQueries queries, CancellationToken cancellationToken) =>
        await queries.FindAsync(id, cancellationToken) is { } news ? Results.Ok(ToResponse(news)) : NotFound();

    private static async Task<IResult> CreateAsync(
        NewsRequest request,
        ClaimsPrincipal user,
        NewsAdministration administration,
        CancellationToken cancellationToken)
    {
        if (InvalidFields(request, needsVersion: false) is { Count: > 0 } invalid)
        {
            return Invalid(invalid);
        }

        var news = await administration.CreateAsync(AccountId(user), request.Title, request.Body, cancellationToken);

        return Results.Created($"/news/{news.Id}", ToResponse(news));
    }

    private static async Task<IResult> EditAsync(
        Guid id,
        NewsRequest request,
        ClaimsPrincipal user,
        NewsAdministration administration,
        CancellationToken cancellationToken)
    {
        if (InvalidFields(request, needsVersion: true) is { Count: > 0 } invalid)
        {
            return Invalid(invalid);
        }

        return Answer(await administration.EditAsync(
            AccountId(user), id, request.Title, request.Body, request.Version!.Value, cancellationToken));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id, ClaimsPrincipal user, NewsAdministration administration, CancellationToken cancellationToken) =>
        Answer(await administration.DeleteAsync(AccountId(user), id, cancellationToken));

    private static async Task<IResult> ReadImageAsync(
        Guid id, HttpRequest request, NewsQueries queries, CancellationToken cancellationToken)
    {
        var knownETag = request.Headers.IfNoneMatch.ToString();
        var image = await queries.ReadImageAsync(id, string.IsNullOrEmpty(knownETag) ? null : knownETag, cancellationToken);
        if (image.Status == PhotoReadStatus.NotFound)
        {
            return NotFound();
        }

        // The type is the one found in the content when the image was kept, and the browser may not guess another.
        var headers = request.HttpContext.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers.CacheControl = "private, no-cache";
        headers.ETag = image.ETag;

        return image.Status == PhotoReadStatus.NotModified
            ? Results.StatusCode(StatusCodes.Status304NotModified)
            : Results.Bytes(image.Data!, image.ContentType);
    }

    // The image is the body itself. What it is comes from its content, never from the name or the type the sender declares.
    private static async Task<IResult> ChangeImageAsync(
        Guid id,
        HttpRequest request,
        ClaimsPrincipal user,
        NewsAdministration administration,
        CancellationToken cancellationToken)
    {
        if (request.ContentLength > NewsImage.MaxBytes)
        {
            return TooLarge();
        }

        var data = await OwnProfileEndpoints.ReadAtMostAsync(request.Body, NewsImage.MaxBytes + 1, cancellationToken);

        return await administration.ChangeImageAsync(AccountId(user), id, data, cancellationToken) switch
        {
            NewsStatus.Done => Results.NoContent(),
            NewsStatus.TooLarge => TooLarge(),
            NewsStatus.NotAnImage => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: NewsProblem.ImageNotAnImageTitle),
            _ => NotFound(),
        };
    }

    private static async Task<IResult> RemoveImageAsync(
        Guid id, ClaimsPrincipal user, NewsAdministration administration, CancellationToken cancellationToken) =>
        Answer(await administration.RemoveImageAsync(AccountId(user), id, cancellationToken));

    private static IResult TooLarge() =>
        Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: NewsProblem.ImageTooLargeTitle);

    private static List<string> InvalidFields(NewsRequest? request, bool needsVersion)
    {
        var fields = new List<string>();
        if (request is null || !NewsItem.IsValidTitle(request.Title))
        {
            fields.Add(NewsProblem.Fields.Title);
        }

        if (request is null || !NewsItem.IsValidBody(request.Body))
        {
            fields.Add(NewsProblem.Fields.Body);
        }

        if (needsVersion && request?.Version is null)
        {
            fields.Add(NewsProblem.Fields.Version);
        }

        return fields;
    }

    private static NewsResponse ToResponse(NewsDetail news) =>
        new(news.Id, news.Title, news.Body, news.CreatedAt, news.UpdatedAt, news.Version, news.HasImage);

    private static Guid AccountId(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private static IResult Invalid(IReadOnlyList<string> fields) =>
        Results.ValidationProblem(
            fields.ToDictionary(field => field, _ => new[] { "It is not valid." }), title: NewsProblem.InvalidTitle);

    // The same answer for news of another company and for news that does not exist.
    private static IResult NotFound() =>
        Results.Problem(statusCode: StatusCodes.Status404NotFound, title: NewsProblem.NotFoundTitle);

    private static IResult Answer(NewsStatus status) =>
        status switch
        {
            NewsStatus.Done => Results.NoContent(),
            NewsStatus.Stale => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: NewsProblem.StaleTitle),
            _ => NotFound(),
        };
}

using System.Security.Claims;
using CoreHr.Api.Companies;
using CoreHr.Api.Employees;
using CoreHr.Contracts.News;
using CoreHr.Domain.News;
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
    }

    private static async Task<IResult> ListAsync(int? page, NewsQueries queries, CancellationToken cancellationToken)
    {
        // Capped so the number of rows to skip still fits.
        var number = Math.Clamp(page ?? 1, 1, int.MaxValue / NewsQueries.PageSize);
        var found = await queries.ListAsync(number, cancellationToken);

        return Results.Ok(new NewsListResponse(
            [.. found.Rows.Select(row => new NewsSummaryResponse(row.Id, row.Title, row.Excerpt, row.CreatedAt, row.HasImage))],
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

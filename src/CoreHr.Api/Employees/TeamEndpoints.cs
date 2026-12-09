using System.Security.Claims;
using CoreHr.Contracts.Employees;
using CoreHr.Infrastructure.Employees;

namespace CoreHr.Api.Employees;

/// <summary>What a manager sees of their team. The company and the person come from the signed-in account, never from the request.</summary>
internal static class TeamEndpoints
{
    public const string ManagerPolicy = "Manager";

    public static void MapTeam(this IEndpointRouteBuilder app)
    {
        var team = app.MapGroup("/team").RequireAuthorization(ManagerPolicy);

        team.MapGet("/", ListAsync);
        team.MapGet("/{id:guid}", GetAsync);
    }

    private static async Task<IResult> ListAsync(int? page, ClaimsPrincipal user, TeamQueries queries, CancellationToken cancellationToken)
    {
        // Capped so the number of rows to skip still fits.
        var number = Math.Clamp(page ?? 1, 1, int.MaxValue / TeamQueries.PageSize);
        var found = await queries.ListAsync(AccountId(user), number, cancellationToken);

        return Results.Ok(new TeamListResponse([.. found.Rows.Select(ToResponse)], found.Total, number, TeamQueries.PageSize));
    }

    private static async Task<IResult> GetAsync(Guid id, ClaimsPrincipal user, TeamQueries queries, CancellationToken cancellationToken) =>
        await queries.FindAsync(AccountId(user), id, cancellationToken) is { } member
            ? Results.Ok(ToResponse(member))
            // The same answer for someone of another team, of another company and for no one.
            : Results.Problem(statusCode: StatusCodes.Status404NotFound, title: EmployeeProblem.NotFoundTitle);

    private static TeamMemberResponse ToResponse(TeamMemberRow row) => new(
        row.Id, row.FirstName, row.LastName, row.WorkEmail, row.PositionName, row.DepartmentName, row.ManagerName, row.HireDate);

    private static Guid AccountId(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
}

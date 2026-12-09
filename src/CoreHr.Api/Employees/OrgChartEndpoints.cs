using CoreHr.Contracts.Employees;
using CoreHr.Infrastructure.Employees;

namespace CoreHr.Api.Employees;

/// <summary>Who works in the company and under whom. Any account of the company sees it; the company comes from the account.</summary>
internal static class OrgChartEndpoints
{
    public const string CompanyAccountPolicy = "CompanyAccount";

    public static void MapOrgChart(this IEndpointRouteBuilder app) =>
        app.MapGet("/org-chart", ListAsync).RequireAuthorization(CompanyAccountPolicy);

    private static async Task<IResult> ListAsync(OrgChartQueries queries, CancellationToken cancellationToken)
    {
        var rows = await queries.ListAsync(cancellationToken);

        return Results.Ok(rows.Select(row => new OrgChartNodeResponse(row.Id, row.ManagerId, row.FirstName, row.LastName, row.PositionName, row.HasPhoto)));
    }
}

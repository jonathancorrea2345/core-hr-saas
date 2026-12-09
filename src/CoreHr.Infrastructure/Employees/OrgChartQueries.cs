using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Infrastructure.Employees;

/// <summary>Someone in the org chart: name, position, boss and whether they have a photo, never anything else.</summary>
public sealed record OrgChartRow(Guid Id, Guid? ManagerId, string FirstName, string LastName, string? PositionName, bool HasPhoto);

/// <summary>The people who work in the company of the caller and who they report to. The company comes from the signed-in account.</summary>
public sealed class OrgChartQueries(MutableTenantContext tenant, CoreHrDbContext context)
{
    /// <summary>Everyone active, ordered by last and first name.</summary>
    public async Task<IReadOnlyList<OrgChartRow>> ListAsync(CancellationToken cancellationToken)
    {
        _ = tenant.TenantId ?? throw new InvalidOperationException("The org chart needs the company of the caller.");

        // The tenant filter and Row-Level Security leave only the employees and positions of the company.
        return await context.Employees.AsNoTracking()
            .Where(employee => employee.TerminatedOn == null)
            .OrderBy(employee => EF.Functions.Collate(employee.LastName.ToLower(), Collations.Alphabetical))
            .ThenBy(employee => EF.Functions.Collate(employee.FirstName.ToLower(), Collations.Alphabetical))
            .ThenBy(employee => employee.Id)
            .Select(employee => new OrgChartRow(
                employee.Id,
                employee.ManagerId,
                employee.FirstName,
                employee.LastName,
                context.Positions.Where(position => position.Id == employee.PositionId).Select(position => position.Name).SingleOrDefault(),
                context.EmployeePhotos.Any(photo => photo.EmployeeId == employee.Id)))
            .ToListAsync(cancellationToken);
    }
}

public static class OrgChartQueriesExtensions
{
    /// <summary>Registers the reading of the org chart.</summary>
    public static IServiceCollection AddOrgChartQueries(this IServiceCollection services) => services.AddScoped<OrgChartQueries>();
}

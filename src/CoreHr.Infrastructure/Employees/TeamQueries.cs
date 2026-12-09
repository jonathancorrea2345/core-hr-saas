using CoreHr.Domain.Employees;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Infrastructure.Employees;

/// <summary>What a manager sees of someone in their team: the working data, never anything personal.</summary>
public sealed record TeamMemberRow(
    Guid Id, string FirstName, string LastName, string WorkEmail, string? PositionName, string? DepartmentName, string? ManagerName,
    DateOnly HireDate);

public sealed record TeamPage(IReadOnlyList<TeamMemberRow> Rows, int Total);

/// <summary>
/// The team of the employee an account is tied to: that employee and everyone active who reports to them, directly or
/// not. An account tied to nobody has no team. The company comes from the signed-in account.
/// </summary>
public sealed class TeamQueries(MutableTenantContext tenant, CoreHrDbContext context)
{
    public const int PageSize = 20;

    /// <summary>One page of the team, ordered by last and first name.</summary>
    public async Task<TeamPage> ListAsync(Guid accountId, int page, CancellationToken cancellationToken)
    {
        if (await TeamOfAsync(accountId, cancellationToken) is not { } team)
        {
            return new TeamPage([], 0);
        }

        var total = await team.CountAsync(cancellationToken);
        var rows = await Rows(team)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(cancellationToken);

        return new TeamPage(rows, total);
    }

    /// <summary>A member of the team, or null when there is no such person in it, whatever the reason.</summary>
    public async Task<TeamMemberRow?> FindAsync(Guid accountId, Guid employeeId, CancellationToken cancellationToken) =>
        await TeamOfAsync(accountId, cancellationToken) is { } team
            ? await Rows(team.Where(employee => employee.Id == employeeId)).SingleOrDefaultAsync(cancellationToken)
            : null;

    // Null when the account is tied to nobody.
    private async Task<IQueryable<Employee>?> TeamOfAsync(Guid accountId, CancellationToken cancellationToken)
    {
        _ = tenant.TenantId ?? throw new InvalidOperationException("A team needs the company of the caller.");

        // The tenant filter and Row-Level Security leave only the accounts and employees of the company.
        var own = await context.Accounts.AsNoTracking()
            .Where(account => account.Id == accountId)
            .Select(account => account.EmployeeId)
            .SingleOrDefaultAsync(cancellationToken);
        if (own is not { } employeeId)
        {
            return null;
        }

        // Only who is active can be in a team, and each line of reporting is a pair: the ids and their managers are
        // enough to walk it, which is far lighter than a recursive query over the whole table.
        var active = await context.Employees.AsNoTracking()
            .Where(employee => employee.TerminatedOn == null)
            .Select(employee => new { employee.Id, employee.ManagerId })
            .ToListAsync(cancellationToken);
        var reports = active.Where(pair => pair.ManagerId != null).ToLookup(pair => pair.ManagerId!.Value, pair => pair.Id);

        var members = new List<Guid>();
        if (active.Any(pair => pair.Id == employeeId))
        {
            members.Add(employeeId);
        }

        // Reporting lines have no cycles (see Hierarchy), but the database does not forbid them: an id seen is not walked
        // again, so a loop that got into the data cannot keep this going.
        var seen = new HashSet<Guid>(members);
        for (var index = 0; index < members.Count; index++)
        {
            foreach (var report in reports[members[index]].Where(seen.Add))
            {
                members.Add(report);
            }
        }

        return context.Employees.AsNoTracking().Where(employee => members.Contains(employee.Id));
    }

    private IQueryable<TeamMemberRow> Rows(IQueryable<Employee> team) => team
        .OrderBy(employee => EF.Functions.Collate(employee.LastName.ToLower(), Collations.Alphabetical))
        .ThenBy(employee => EF.Functions.Collate(employee.FirstName.ToLower(), Collations.Alphabetical))
        .ThenBy(employee => employee.Id)
        .Select(employee => new TeamMemberRow(
            employee.Id,
            employee.FirstName,
            employee.LastName,
            employee.WorkEmail,
            context.Positions.Where(position => position.Id == employee.PositionId).Select(position => position.Name).SingleOrDefault(),
            context.Departments.Where(department => department.Id == employee.DepartmentId).Select(department => department.Name).SingleOrDefault(),
            context.Employees
                .Where(manager => manager.Id == employee.ManagerId)
                .Select(manager => manager.FirstName + " " + manager.LastName)
                .SingleOrDefault(),
            employee.HireDate));
}

public static class TeamQueriesExtensions
{
    /// <summary>Registers the reading of the team of a manager.</summary>
    public static IServiceCollection AddTeamQueries(this IServiceCollection services) => services.AddScoped<TeamQueries>();
}

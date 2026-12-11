using System.Data;
using CoreHr.Domain.Auditing;
using CoreHr.Domain.Employees;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Infrastructure.Employees;

/// <param name="Manager">The current manager, when there is one.</param>
/// <param name="History">Oldest first, each entry with the name its manager has now.</param>
/// <param name="Accounts">The accounts of the employee. Only their email, role and state may leave the system.</param>
public sealed record PersonalData(
    Employee Employee,
    string DocumentType,
    string? Position,
    string? Department,
    Employee? Manager,
    IReadOnlyList<(EmployeeAssignment Entry, Employee? Manager)> History,
    IReadOnlyList<EmployeeTermination> Terminations,
    EmployeePhoto? Photo,
    IReadOnlyList<Account> Accounts);

/// <summary>
/// Everything personal that is kept about one employee, to be handed over. Reading it is recorded, without any of what
/// was read. The caller must have checked that the account may see this employee.
/// </summary>
public sealed class PersonalDataReader(MutableTenantContext tenant, CoreHrDbContext context)
{
    /// <summary>The data of an employee of the company, or null when the company has no such employee.</summary>
    public async Task<PersonalData?> ReadAsync(Guid employeeId, Guid accountId, CancellationToken cancellationToken)
    {
        var companyId = CompanyId();

        // One snapshot, so a change made meanwhile is either wholly in the file or wholly out of it.
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);

        // A query, not a lookup by key: the tenant filter and Row-Level Security leave only this company's employees.
        var employee = await context.Employees.AsNoTracking()
            .SingleOrDefaultAsync(found => found.Id == employeeId, cancellationToken);
        if (employee is null)
        {
            return null;
        }

        var documentType = await context.IdentityDocumentTypes
            .Where(type => type.Id == employee.DocumentTypeId)
            .Select(type => type.Name)
            .SingleAsync(cancellationToken);
        var position = await context.Positions
            .Where(found => found.Id == employee.PositionId)
            .Select(found => found.Name)
            .SingleOrDefaultAsync(cancellationToken);
        // The whole path, as in the history: on its own a department name is only unique among siblings.
        var departments = await context.Departments.AsNoTracking().ToDictionaryAsync(found => found.Id, cancellationToken);
        var department = employee.DepartmentId is { } departmentId ? Department.PathOf(departmentId, departments) : null;
        var manager = await context.Employees.AsNoTracking()
            .SingleOrDefaultAsync(found => found.Id == employee.ManagerId, cancellationToken);

        var history = await (
                from entry in context.EmployeeAssignments.AsNoTracking().Where(entry => entry.EmployeeId == employeeId)
                join found in context.Employees.AsNoTracking() on entry.ManagerId equals found.Id into managers
                from earlier in managers.DefaultIfEmpty()
                orderby entry.EffectiveFrom
                select new { entry, earlier })
            .ToListAsync(cancellationToken);
        var terminations = await context.EmployeeTerminations.AsNoTracking()
            .Where(termination => termination.EmployeeId == employeeId)
            .OrderBy(termination => termination.TerminatedOn)
            .ToListAsync(cancellationToken);
        var photo = await context.EmployeePhotos.AsNoTracking()
            .SingleOrDefaultAsync(found => found.EmployeeId == employeeId, cancellationToken);

        // The linked ones, and those nobody is linked to that carry the work email. One linked to someone else is theirs.
        var email = employee.WorkEmail.ToUpperInvariant();
        var accounts = await context.Accounts.AsNoTracking()
            .Where(account => account.EmployeeId == employeeId || (account.EmployeeId == null && account.NormalizedEmail == email))
            .OrderBy(account => account.Email)
            .ToListAsync(cancellationToken);

        context.AuditEntries.Add(AuditEntry.Create(
            companyId, accountId, DateTimeOffset.UtcNow, AuditEntry.EmployeeDataExported, subjectId: employeeId));
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new PersonalData(
            employee, documentType, position, department, manager,
            [.. history.Select(row => (row.entry, (Employee?)row.earlier))],
            terminations, photo, accounts);
    }

    /// <summary>The data of the employee of this account, or null when the account has none.</summary>
    public async Task<PersonalData?> ReadOwnAsync(Guid accountId, CancellationToken cancellationToken)
    {
        CompanyId();
        var employeeId = await context.Accounts.AsNoTracking()
            .Where(account => account.Id == accountId)
            .Select(account => account.EmployeeId)
            .SingleOrDefaultAsync(cancellationToken);

        return employeeId is { } found ? await ReadAsync(found, accountId, cancellationToken) : null;
    }

    private Guid CompanyId() =>
        tenant.TenantId ?? throw new InvalidOperationException("Personal data is read within the company of the caller.");
}

public static class PersonalDataReaderExtensions
{
    /// <summary>Registers the reader of the personal data of an employee.</summary>
    public static IServiceCollection AddPersonalData(this IServiceCollection services) =>
        services.AddScoped<PersonalDataReader>();
}

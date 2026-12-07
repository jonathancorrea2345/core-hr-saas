using CoreHr.Domain;
using CoreHr.Domain.Auditing;
using CoreHr.Domain.Employees;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CoreHr.Infrastructure.Employees;

public enum EmployeeStatus
{
    Done,

    /// <summary>No such employee in the company: one of another company is as missing as one that does not exist.</summary>
    NotFound,

    /// <summary>A position, department, document type or manager that the company does not have.</summary>
    UnknownReference,

    DuplicateDocument,

    DuplicateWorkEmail,

    /// <summary>The employee changed after the version the edit was made from.</summary>
    Stale,

    /// <summary>The manager is the employee or someone who reports to them, directly or not.</summary>
    ReportingCycle,
}

/// <param name="Manager">The manager of <paramref name="Employee"/>, when it has one.</param>
/// <param name="UnknownFields">The fields that point to nothing; only with <see cref="EmployeeStatus.UnknownReference"/>.</param>
public sealed record EmployeeResult(
    EmployeeStatus Status, Employee? Employee = null, IReadOnlyList<string>? UnknownFields = null, Employee? Manager = null);

/// <param name="Name">Part of the full name; already read with <see cref="Employee.TryReadNameSearch"/>.</param>
public sealed record EmployeeSearch(string? Name, Guid? DepartmentId, Guid? PositionId, int Page);

public sealed record EmployeeRow(
    Guid Id, string FirstName, string LastName, string WorkEmail, string PositionName, string DepartmentName, Guid DepartmentId);

public sealed record EmployeePage(IReadOnlyList<EmployeeRow> Rows, int Total);

/// <summary>
/// What HR does to the employees of its company. Each change and its audit entries are saved together.
/// The caller must have checked the role of the account and that the details are valid.
/// </summary>
public sealed class EmployeeAdministration(MutableTenantContext tenant, CoreHrDbContext context)
{
    public const int PageSize = 20;

    /// <summary>One page of the employees that match, ordered by last and first name.</summary>
    public async Task<EmployeePage> SearchAsync(EmployeeSearch search, CancellationToken cancellationToken)
    {
        CompanyId();

        var matching = context.Employees.AsNoTracking();
        if (search.Name is { } name)
        {
            // What was typed is text, not a pattern.
            var pattern = $"%{name.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_")}%";
            matching = matching.Where(employee => EF.Functions.Like(employee.SearchName, pattern, @"\"));
        }

        if (search.DepartmentId is { } departmentId)
        {
            matching = matching.Where(employee => employee.DepartmentId == departmentId);
        }

        if (search.PositionId is { } positionId)
        {
            matching = matching.Where(employee => employee.PositionId == positionId);
        }

        var total = await matching.CountAsync(cancellationToken);
        var rows = await matching
            .OrderBy(employee => EF.Functions.Collate(employee.LastName.ToLower(), Collations.Alphabetical))
            .ThenBy(employee => EF.Functions.Collate(employee.FirstName.ToLower(), Collations.Alphabetical))
            .ThenBy(employee => employee.Id)
            .Skip((search.Page - 1) * PageSize)
            .Take(PageSize)
            .Select(employee => new EmployeeRow(
                employee.Id,
                employee.FirstName,
                employee.LastName,
                employee.WorkEmail,
                context.Positions.Where(position => position.Id == employee.PositionId).Select(position => position.Name).Single(),
                context.Departments.Where(department => department.Id == employee.DepartmentId).Select(department => department.Name).Single(), employee.DepartmentId))
            .ToListAsync(cancellationToken);

        return new EmployeePage(rows, total);
    }

    /// <summary>The employee and its manager, or <see cref="EmployeeStatus.NotFound"/>.</summary>
    public async Task<EmployeeResult> FindAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        CompanyId();

        // A query, not a lookup by key: the tenant filter and Row-Level Security leave only this company's employees.
        var employee = await context.Employees.AsNoTracking()
            .SingleOrDefaultAsync(found => found.Id == employeeId, cancellationToken);
        if (employee is null)
        {
            return new EmployeeResult(EmployeeStatus.NotFound);
        }

        var manager = employee.ManagerId is { } managerId
            ? await context.Employees.AsNoTracking().SingleAsync(found => found.Id == managerId, cancellationToken)
            : null;

        return new EmployeeResult(EmployeeStatus.Done, employee, Manager: manager);
    }

    /// <param name="managerEmail">The work email of the manager, as typed; blank for none.</param>
    public async Task<EmployeeResult> CreateAsync(
        Guid accountId, EmployeeDetails details, string? managerEmail, CancellationToken cancellationToken)
    {
        var companyId = CompanyId();
        await using var transaction = await LockCompanyAsync(cancellationToken);

        var (manager, managerUnknown) = await ManagerAsync(managerEmail, cancellationToken);
        if (IsOwnEmail(managerEmail, details))
        {
            return new EmployeeResult(EmployeeStatus.ReportingCycle);
        }

        var unknown = await UnknownReferencesAsync(details, managerUnknown, cancellationToken);
        if (unknown.Count > 0)
        {
            return new EmployeeResult(EmployeeStatus.UnknownReference, UnknownFields: unknown);
        }

        var employee = Employee.Create(companyId, details with { ManagerId = manager?.Id }, DateTimeOffset.UtcNow);
        context.Employees.Add(employee);
        Record(accountId, AuditEntry.EmployeeCreated, employee.Id, employee.CreationChanges());

        var result = await SaveAsync(cancellationToken);
        if (result.Status != EmployeeStatus.Done)
        {
            return result;
        }

        await transaction.CommitAsync(cancellationToken);

        return result with { Employee = employee, Manager = manager };
    }

    public async Task<EmployeeResult> EditAsync(
        Guid accountId,
        Guid employeeId,
        int version,
        EmployeeDetails details,
        string? managerEmail,
        CancellationToken cancellationToken)
    {
        CompanyId();
        await using var transaction = await LockCompanyAsync(cancellationToken);

        // The row stays locked until the change is saved, so the old values recorded are the ones it replaces.
        var employee = await context.Employees
            .FromSql($"SELECT * FROM employees WHERE id = {employeeId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        if (employee is null)
        {
            return new EmployeeResult(EmployeeStatus.NotFound);
        }

        // Read under the lock, so of two edits made from one version only the first finds it.
        if (employee.Version != version)
        {
            return new EmployeeResult(EmployeeStatus.Stale);
        }

        var (manager, managerUnknown) = await ManagerAsync(managerEmail, cancellationToken);
        if (IsOwnEmail(managerEmail, details) || manager?.Id == employee.Id)
        {
            return new EmployeeResult(EmployeeStatus.ReportingCycle);
        }

        var unknown = await UnknownReferencesAsync(details, managerUnknown, cancellationToken);
        if (unknown.Count > 0)
        {
            return new EmployeeResult(EmployeeStatus.UnknownReference, UnknownFields: unknown);
        }

        if (manager is not null && manager.Id != employee.ManagerId
            && await WouldCloseACycleAsync(employee.Id, manager.Id, cancellationToken))
        {
            return new EmployeeResult(EmployeeStatus.ReportingCycle);
        }

        var changes = employee.Edit(details with { ManagerId = manager?.Id });
        if (changes.Count == 0)
        {
            return new EmployeeResult(EmployeeStatus.Done);
        }

        if (changes.Any(change => change.Field == EmployeeFields.WorkEmail))
        {
            var reports = await context.Employees
                .Where(report => report.ManagerId == employee.Id)
                .ToListAsync(cancellationToken);
            reports.ForEach(report => report.OutdateOpenEdits());
        }

        Record(accountId, AuditEntry.EmployeeEdited, employee.Id, changes);
        var result = await SaveAsync(cancellationToken);
        if (result.Status == EmployeeStatus.Done)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }

    // Whoever writes an employee waits its turn on the company, so two assignments at the same moment cannot close a
    // cycle between them. NO KEY: rows that only point to the company, such as audit entries, do not have to wait.
    private async Task<IDbContextTransaction> LockCompanyAsync(CancellationToken cancellationToken)
    {
        var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await context.Companies.FromSql($"SELECT * FROM companies FOR NO KEY UPDATE").SingleAsync(cancellationToken);

        return transaction;
    }

    // Unknown when something was typed and nobody of the company has it.
    private async Task<(Employee? Manager, bool Unknown)> ManagerAsync(string? typed, CancellationToken cancellationToken)
    {
        if (!Employee.TryReadManagerEmail(typed, out var email))
        {
            return (null, true);
        }

        if (email is null)
        {
            return (null, false);
        }

        // Compared as the unique index does; the tenant filter and Row-Level Security still apply.
        var manager = await context.Employees
            .FromSql($"SELECT * FROM employees WHERE lower(work_email) = lower({email})")
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);

        return (manager, manager is null);
    }

    // The email this same request gives the employee names them too, even before it is saved.
    private static bool IsOwnEmail(string? managerEmail, EmployeeDetails details) =>
        Employee.TryReadManagerEmail(managerEmail, out var manager) && manager is not null
        && Employee.TryReadManagerEmail(details.WorkEmail, out var own)
        && string.Equals(manager, own, StringComparison.OrdinalIgnoreCase);

    private async Task<bool> WouldCloseACycleAsync(Guid employeeId, Guid managerId, CancellationToken cancellationToken)
    {
        var managers = await context.Employees
            .Where(employee => employee.ManagerId != null)
            .Select(employee => new { employee.Id, employee.ManagerId })
            .ToDictionaryAsync(line => line.Id, line => line.ManagerId, cancellationToken);

        return Hierarchy.WouldCreateCycle(employeeId, managerId, id => managers.GetValueOrDefault(id));
    }

    private async Task<IReadOnlyList<string>> UnknownReferencesAsync(
        EmployeeDetails details, bool managerUnknown, CancellationToken cancellationToken)
    {
        var unknown = new List<string>();
        if (!await context.IdentityDocumentTypes.AnyAsync(type => type.Id == details.DocumentTypeId, cancellationToken))
        {
            unknown.Add(EmployeeFields.DocumentType);
        }

        if (!await context.Positions.AnyAsync(position => position.Id == details.PositionId, cancellationToken))
        {
            unknown.Add(EmployeeFields.Position);
        }

        if (!await context.Departments.AnyAsync(department => department.Id == details.DepartmentId, cancellationToken))
        {
            unknown.Add(EmployeeFields.Department);
        }

        if (managerUnknown)
        {
            unknown.Add(EmployeeFields.Manager);
        }

        return unknown;
    }

    private void Record(Guid accountId, string action, Guid employeeId, IReadOnlyList<EmployeeChange> changes)
    {
        var companyId = CompanyId();
        var occurredAt = DateTimeOffset.UtcNow;
        context.AuditEntries.AddRange(changes.Select(change => AuditEntry.Create(
            companyId, accountId, occurredAt, action, change.Field, change.OldValue, change.NewValue, employeeId)));
    }

    // The database decides: two requests at the same moment cannot both win, and a position, department or type
    // deleted after it was found is reported as unknown.
    private async Task<EmployeeResult> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException violation && Explain(violation) is { } result)
        {
            return result;
        }

        return new EmployeeResult(EmployeeStatus.Done);
    }

    private static EmployeeResult? Explain(PostgresException violation) =>
        (violation.SqlState, violation.ConstraintName) switch
        {
            (PostgresErrorCodes.UniqueViolation, "ix_employees_document") => new(EmployeeStatus.DuplicateDocument),
            (PostgresErrorCodes.UniqueViolation, "ix_employees_work_email") => new(EmployeeStatus.DuplicateWorkEmail),
            (PostgresErrorCodes.ForeignKeyViolation, "FK_employees_identity_document_types_tenant_id_document_type_id") =>
                Unknown(EmployeeFields.DocumentType),
            (PostgresErrorCodes.ForeignKeyViolation, "FK_employees_positions_tenant_id_position_id") =>
                Unknown(EmployeeFields.Position),
            (PostgresErrorCodes.ForeignKeyViolation, "FK_employees_departments_tenant_id_department_id") =>
                Unknown(EmployeeFields.Department),
            _ => null,
        };

    private static EmployeeResult Unknown(string field) =>
        new(EmployeeStatus.UnknownReference, UnknownFields: [field]);

    private Guid CompanyId() =>
        tenant.TenantId ?? throw new InvalidOperationException("Administering employees needs the company of the caller.");
}

public static class EmployeeAdministrationExtensions
{
    /// <summary>Registers the service that keeps the employees of a company.</summary>
    public static IServiceCollection AddEmployeeAdministration(this IServiceCollection services) =>
        services.AddScoped<EmployeeAdministration>();
}

using CoreHr.Domain.Auditing;
using CoreHr.Domain.Employees;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CoreHr.Infrastructure.Employees;

public enum EmployeeStatus
{
    Done,

    /// <summary>No such employee in the company: one of another company is as missing as one that does not exist.</summary>
    NotFound,

    /// <summary>A position, department or document type that the company does not have.</summary>
    UnknownReference,

    DuplicateDocument,

    DuplicateWorkEmail,

    /// <summary>The employee changed after the version the edit was made from.</summary>
    Stale,
}

/// <param name="UnknownFields">The fields that point to nothing; only with <see cref="EmployeeStatus.UnknownReference"/>.</param>
public sealed record EmployeeResult(EmployeeStatus Status, Employee? Employee = null, IReadOnlyList<string>? UnknownFields = null);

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

    public Task<Employee?> FindAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        CompanyId();

        // A query, not a lookup by key: the tenant filter and Row-Level Security leave only this company's employees.
        return context.Employees.AsNoTracking().SingleOrDefaultAsync(employee => employee.Id == employeeId, cancellationToken);
    }

    public async Task<EmployeeResult> CreateAsync(Guid accountId, EmployeeDetails details, CancellationToken cancellationToken)
    {
        var employee = Employee.Create(CompanyId(), details, DateTimeOffset.UtcNow);
        var unknown = await UnknownReferencesAsync(details, cancellationToken);
        if (unknown.Count > 0)
        {
            return new EmployeeResult(EmployeeStatus.UnknownReference, UnknownFields: unknown);
        }

        context.Employees.Add(employee);
        Record(accountId, AuditEntry.EmployeeCreated, employee.Id, employee.CreationChanges());

        var result = await SaveAsync(cancellationToken);

        return result.Status == EmployeeStatus.Done ? result with { Employee = employee } : result;
    }

    public async Task<EmployeeResult> EditAsync(
        Guid accountId, Guid employeeId, int version, EmployeeDetails details, CancellationToken cancellationToken)
    {
        CompanyId();

        // The row stays locked until the change is saved, so the old values recorded are the ones it replaces.
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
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

        var unknown = await UnknownReferencesAsync(details, cancellationToken);
        if (unknown.Count > 0)
        {
            return new EmployeeResult(EmployeeStatus.UnknownReference, UnknownFields: unknown);
        }

        var changes = employee.Edit(details);
        if (changes.Count == 0)
        {
            return new EmployeeResult(EmployeeStatus.Done);
        }

        Record(accountId, AuditEntry.EmployeeEdited, employee.Id, changes);
        var result = await SaveAsync(cancellationToken);
        if (result.Status == EmployeeStatus.Done)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }

    private async Task<IReadOnlyList<string>> UnknownReferencesAsync(EmployeeDetails details, CancellationToken cancellationToken)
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

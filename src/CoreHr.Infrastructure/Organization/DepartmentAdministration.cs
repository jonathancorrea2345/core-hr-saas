using CoreHr.Domain;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CoreHr.Infrastructure.Organization;

public enum DepartmentStatus
{
    Done,

    /// <summary>Some employee uses the department, so it cannot be deleted.</summary>
    InUse,

    /// <summary>No such department in the company: one of another company is as missing as one that does not exist.</summary>
    NotFound,

    /// <summary>The chosen parent is not a department of the company.</summary>
    ParentNotFound,

    /// <summary>Another department with the same parent already has this name.</summary>
    DuplicateName,

    /// <summary>The move would put the department under itself or under one of its descendants.</summary>
    Cycle,

    /// <summary>The department still has subdepartments.</summary>
    HasChildren,
}

public sealed record DepartmentResult(DepartmentStatus Status, Department? Department = null);

/// <summary>What HR does to the departments of its company.</summary>
public sealed class DepartmentAdministration(MutableTenantContext tenant, CoreHrDbContext context)
{
    private const string SiblingNameIndex = "ix_departments_sibling_name";

    public async Task<IReadOnlyList<Department>> ListAsync(CancellationToken cancellationToken) =>
        await context.Departments.AsNoTracking().OrderBy(department => EF.Functions.Collate(department.Name.ToLower(), Collations.Alphabetical)).ToListAsync(cancellationToken);

    /// <summary>Creates a department. The name must already be valid: the endpoint checks it.</summary>
    public async Task<DepartmentResult> CreateAsync(string name, Guid? parentId, CancellationToken cancellationToken)
    {
        var companyId = CompanyId();

        // A query, not a lookup by key: the tenant filter and Row-Level Security leave only this company's departments.
        Department? parent = null;
        if (parentId is { } id)
        {
            parent = await context.Departments.SingleOrDefaultAsync(department => department.Id == id, cancellationToken);
            if (parent is null)
            {
                return new DepartmentResult(DepartmentStatus.ParentNotFound);
            }
        }

        var department = Department.Create(companyId, name, DateTimeOffset.UtcNow, parent);
        context.Departments.Add(department);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicateName(exception))
        {
            // The unique index decides, so two requests at the same moment cannot both win.
            return new DepartmentResult(DepartmentStatus.DuplicateName);
        }
        catch (DbUpdateException exception) when (SqlStateOf(exception) == PostgresErrorCodes.ForeignKeyViolation)
        {
            // The parent was deleted after it was found.
            return new DepartmentResult(DepartmentStatus.ParentNotFound);
        }

        return new DepartmentResult(DepartmentStatus.Done, department);
    }

    /// <summary>Renames a department and moves it under another one, or to the top, in one step.</summary>
    public async Task<DepartmentStatus> UpdateAsync(Guid departmentId, string name, Guid? parentId, CancellationToken cancellationToken)
    {
        CompanyId();

        // The company row is locked until the change is saved, so two moves at the same moment run one after the
        // other and the second one sees the tree the first one left, which is what keeps it without cycles.
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await context.Companies.FromSql($"SELECT * FROM companies FOR UPDATE").SingleAsync(cancellationToken);

        var departments = await context.Departments.ToListAsync(cancellationToken);
        var department = departments.SingleOrDefault(found => found.Id == departmentId);
        if (department is null)
        {
            return DepartmentStatus.NotFound;
        }

        if (parentId is { } id && departments.All(found => found.Id != id))
        {
            return DepartmentStatus.ParentNotFound;
        }

        var parents = departments.ToDictionary(found => found.Id, found => found.ParentId);
        Guid? ParentOf(Guid candidate) => parents.GetValueOrDefault(candidate);

        if (parentId != department.ParentId)
        {
            if (Hierarchy.WouldCreateCycle(department.Id, parentId, ParentOf))
            {
                return DepartmentStatus.Cycle;
            }

            department.MoveTo(parentId, ParentOf);
        }

        department.Rename(name);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicateName(exception))
        {
            return DepartmentStatus.DuplicateName;
        }

        await transaction.CommitAsync(cancellationToken);

        return DepartmentStatus.Done;
    }

    /// <summary>Deletes a department that has no subdepartments.</summary>
    public async Task<DepartmentStatus> DeleteAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        CompanyId();

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await context.Companies.FromSql($"SELECT * FROM companies FOR UPDATE").SingleAsync(cancellationToken);

        var department = await context.Departments.SingleOrDefaultAsync(found => found.Id == departmentId, cancellationToken);
        if (department is null)
        {
            return DepartmentStatus.NotFound;
        }

        if (await context.Departments.AnyAsync(found => found.ParentId == departmentId, cancellationToken))
        {
            return DepartmentStatus.HasChildren;
        }

        context.Departments.Remove(department);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsStillReferenced(exception))
        {
            // Either employees use it, or a subdepartment was created after the check, as creating takes no company lock.
            return ((PostgresException)exception.InnerException!).ConstraintName == "FK_employees_departments_tenant_id_department_id"
                ? DepartmentStatus.InUse
                : DepartmentStatus.HasChildren;
        }

        await transaction.CommitAsync(cancellationToken);

        return DepartmentStatus.Done;
    }

    // A foreign key declared to restrict reports its own code, not the one of a plain foreign key.
    private static bool IsStillReferenced(DbUpdateException exception) =>
        SqlStateOf(exception) is PostgresErrorCodes.RestrictViolation or PostgresErrorCodes.ForeignKeyViolation;

    private Guid CompanyId() =>
        tenant.TenantId ?? throw new InvalidOperationException("Administering departments needs the company of the caller.");

    private static string? SqlStateOf(DbUpdateException exception) => (exception.InnerException as PostgresException)?.SqlState;

    // Only the sibling-name index means "duplicate name"; any other unique violation is not that.
    private static bool IsDuplicateName(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: SiblingNameIndex };
}

public static class DepartmentAdministrationExtensions
{
    /// <summary>Registers the service that keeps the departments of a company.</summary>
    public static IServiceCollection AddDepartmentAdministration(this IServiceCollection services) =>
        services.AddScoped<DepartmentAdministration>();
}

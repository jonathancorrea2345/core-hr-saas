using CoreHr.Domain.Auditing;
using CoreHr.Domain.Employees;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Infrastructure.Employees;

/// <summary>
/// The record of the employee an account is tied to, which they read whole and of which they change only the contact
/// data. The company and the person come from the signed-in account, never from the request.
/// </summary>
public sealed class OwnProfile(MutableTenantContext tenant, CoreHrDbContext context)
{
    /// <summary>The record, or NotFound when the account is tied to nobody.</summary>
    public async Task<EmployeeResult> ReadAsync(Guid accountId, CancellationToken cancellationToken)
    {
        CompanyId();
        if (await EmployeeIdAsync(accountId, cancellationToken) is not { } employeeId)
        {
            return new EmployeeResult(EmployeeStatus.NotFound);
        }

        var employee = await context.Employees.AsNoTracking().SingleOrDefaultAsync(found => found.Id == employeeId, cancellationToken);
        if (employee is null)
        {
            return new EmployeeResult(EmployeeStatus.NotFound);
        }

        var manager = employee.ManagerId is { } managerId
            ? await context.Employees.AsNoTracking().SingleOrDefaultAsync(found => found.Id == managerId, cancellationToken)
            : null;
        var company = await context.Companies.AsNoTracking().SingleAsync(cancellationToken);

        return new EmployeeResult(EmployeeStatus.Done, employee, Manager: manager, Today: company.Today(DateTimeOffset.UtcNow));
    }

    /// <summary>
    /// Replaces the contact data of the record. Everything is saved together or nothing is; the fields are validated
    /// by the caller with <see cref="Employee.InvalidContactFields"/>.
    /// </summary>
    public async Task<EmployeeResult> ChangeContactAsync(
        Guid accountId, int version, string? phone, string? personalEmail, string? address, CancellationToken cancellationToken)
    {
        CompanyId();
        if (await EmployeeIdAsync(accountId, cancellationToken) is not { } employeeId)
        {
            return new EmployeeResult(EmployeeStatus.NotFound);
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // The row stays locked until the change is saved, so of two changes made from one version only the first finds it.
        var employee = await context.Employees
            .FromSql($"SELECT * FROM employees WHERE id = {employeeId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        if (employee is null)
        {
            return new EmployeeResult(EmployeeStatus.NotFound);
        }

        if (employee.IsTerminated)
        {
            return new EmployeeResult(EmployeeStatus.Terminated);
        }

        if (employee.Version != version)
        {
            return new EmployeeResult(EmployeeStatus.Stale);
        }

        var changes = employee.EditContact(phone, personalEmail, address);
        if (changes.Count == 0)
        {
            return new EmployeeResult(EmployeeStatus.Done);
        }

        // Only the names of the fields: the values are personal data.
        var occurredAt = DateTimeOffset.UtcNow;
        context.AuditEntries.AddRange(changes.Select(change => AuditEntry.Create(
            employee.TenantId, accountId, occurredAt, AuditEntry.EmployeeEdited, change.Field, change.OldValue, change.NewValue, employee.Id)));
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new EmployeeResult(EmployeeStatus.Done);
    }

    // The tenant filter and Row-Level Security leave only the accounts of the company.
    private Task<Guid?> EmployeeIdAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.Accounts.AsNoTracking()
            .Where(account => account.Id == accountId)
            .Select(account => account.EmployeeId)
            .SingleOrDefaultAsync(cancellationToken);

    private Guid CompanyId() =>
        tenant.TenantId ?? throw new InvalidOperationException("The own profile needs the company of the caller.");
}

public static class OwnProfileExtensions
{
    /// <summary>Registers the service that reads and changes the record of the signed-in employee.</summary>
    public static IServiceCollection AddOwnProfile(this IServiceCollection services) =>
        services.AddScoped<OwnProfile>();
}

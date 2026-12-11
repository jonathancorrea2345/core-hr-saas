using CoreHr.Domain.Auditing;
using CoreHr.Domain.Employees;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Infrastructure.Employees;

/// <summary>What came of putting or removing the photo.</summary>
public enum PhotoStatus
{
    Done,
    NotFound,
    NotAnImage,
    TooLarge,
}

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

        var hasPhoto = await context.EmployeePhotos.AsNoTracking().AnyAsync(photo => photo.EmployeeId == employeeId, cancellationToken);

        return new EmployeeResult(EmployeeStatus.Done, employee, Manager: manager, Today: company.Today(DateTimeOffset.UtcNow), HasPhoto: hasPhoto);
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

    /// <summary>
    /// Keeps the photo as the one of the employee, in place of the one they had. The file is checked here by its content;
    /// a file that fails leaves the old photo and the audit as they were. Only the fact is audited, never the picture.
    /// </summary>
    public async Task<PhotoStatus> ChangePhotoAsync(Guid accountId, byte[] data, CancellationToken cancellationToken)
    {
        var companyId = CompanyId();
        if (await EmployeeIdAsync(accountId, cancellationToken) is not { } employeeId)
        {
            return PhotoStatus.NotFound;
        }

        switch (EmployeePhoto.Check(data, out var contentType))
        {
            case PhotoCheck.TooLarge:
                return PhotoStatus.TooLarge;
            case PhotoCheck.NotAnImage:
                return PhotoStatus.NotAnImage;
        }

        var now = DateTimeOffset.UtcNow;
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // Two uploads of a first photo at once would both find none and both insert; this makes the second wait for the first.
        await context.LockPhotoOfAsync(employeeId, cancellationToken);

        // Asked after the lock, which an anonymization also takes: nobody anonymized gets a photo again.
        if (await context.Employees.AnyAsync(employee => employee.Id == employeeId && employee.AnonymizedAt != null, cancellationToken))
        {
            return PhotoStatus.NotFound;
        }

        var photo = await context.EmployeePhotos.SingleOrDefaultAsync(found => found.EmployeeId == employeeId, cancellationToken);
        if (photo is null)
        {
            context.EmployeePhotos.Add(EmployeePhoto.Create(companyId, employeeId, contentType!, data, now));
        }
        else
        {
            photo.Replace(contentType!, data, now);
        }

        context.AuditEntries.Add(AuditEntry.Create(companyId, accountId, now, AuditEntry.EmployeePhotoChanged, subjectId: employeeId));
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return PhotoStatus.Done;
    }

    /// <summary>Removes the photo of the employee; having none is not a failure, and nothing is audited then.</summary>
    public async Task<PhotoStatus> RemovePhotoAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var companyId = CompanyId();
        if (await EmployeeIdAsync(accountId, cancellationToken) is not { } employeeId)
        {
            return PhotoStatus.NotFound;
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var removed = await context.EmployeePhotos.Where(photo => photo.EmployeeId == employeeId).ExecuteDeleteAsync(cancellationToken);
        if (removed > 0)
        {
            context.AuditEntries.Add(AuditEntry.Create(
                companyId, accountId, DateTimeOffset.UtcNow, AuditEntry.EmployeePhotoRemoved, subjectId: employeeId));
            await context.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return PhotoStatus.Done;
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

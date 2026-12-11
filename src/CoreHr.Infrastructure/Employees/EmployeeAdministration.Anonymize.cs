using CoreHr.Domain.Accounts;
using CoreHr.Domain.Auditing;
using CoreHr.Infrastructure.Accounts;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Infrastructure.Employees;

public sealed partial class EmployeeAdministration
{
    /// <summary>
    /// Removes for good whatever identifies an employee who left: their data, their photo and the email and password of
    /// their accounts. Refused while one of those accounts is an HR or Company Admin that is not deactivated, because HR
    /// does not administer accounts. Everything is saved together or nothing is.
    /// </summary>
    public async Task<EmployeeResult> AnonymizeAsync(
        Guid accountId, Guid employeeId, int version, CancellationToken cancellationToken)
    {
        var companyId = CompanyId();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // First this lock, then the company, then the employee: a photo upload holds the first while it needs the others.
        await context.LockPhotoOfAsync(employeeId, cancellationToken);
        var company = await LockCompanyAsync(cancellationToken);
        var employee = await context.Employees
            .FromSql($"SELECT * FROM employees WHERE id = {employeeId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        if (employee is null)
        {
            return new EmployeeResult(EmployeeStatus.NotFound);
        }

        if (employee.IsAnonymized)
        {
            return new EmployeeResult(EmployeeStatus.Anonymized);
        }

        if (!employee.IsTerminated)
        {
            return new EmployeeResult(EmployeeStatus.NotTerminated);
        }

        if (employee.Version != version)
        {
            return new EmployeeResult(EmployeeStatus.Stale);
        }

        // Read before the work email is replaced: it is how the unlinked ones are found.
        var accounts = await context.Accounts.OfEmployee(employee).ToListAsync(cancellationToken);
        if (accounts.Any(account => !account.IsDeactivated && account.Role is AccountRole.Hr or AccountRole.CompanyAdmin))
        {
            return new EmployeeResult(EmployeeStatus.PrivilegedAccount);
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var account in accounts)
        {
            if (!account.IsDeactivated)
            {
                account.Deactivate(now);
                context.AuditEntries.Add(AuditEntry.Create(
                    companyId, accountId, now, AuditEntry.AccountDeactivated, account.Id.ToString()));
            }

            account.Anonymize();
        }

        employee.Anonymize(company.DefaultLanguage, now);
        await context.EmployeePhotos.Where(photo => photo.EmployeeId == employeeId).ExecuteDeleteAsync(cancellationToken);
        context.AuditEntries.Add(AuditEntry.Create(
            companyId, accountId, now, AuditEntry.EmployeeAnonymized, subjectId: employeeId));

        var result = await SaveAsync(cancellationToken);
        if (result.Status == EmployeeStatus.Done)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }
}

using CoreHr.Domain.Accounts;
using CoreHr.Domain.Auditing;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Infrastructure.Accounts;

public enum AdministrationStatus
{
    Done,

    /// <summary>No such account in the company: one of another company is as missing as one that does not exist.</summary>
    NotFound,

    AlreadyDeactivated,

    /// <summary>The change would leave the company without an active Company Admin.</summary>
    LastCompanyAdmin,
}

/// <summary>What the Company Admin does to the accounts of the company: deactivate them and change their role.</summary>
public sealed class UserAdministration(
    MutableTenantContext tenant,
    UserManager<Account> users,
    CoreHrDbContext context)
{
    /// <summary>Deactivates an account for good and closes its sessions, audited, unless it is the last active Company Admin.</summary>
    public async Task<AdministrationStatus> DeactivateAsync(Guid accountId, Guid actorId, CancellationToken cancellationToken)
    {
        var companyId = tenant.TenantId ?? throw new InvalidOperationException("Administering accounts needs the company of the caller.");

        // The company row is locked until the change and its entry are saved, so two changes at the same moment run
        // one after the other and each one counts the Company Admins the previous one left.
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await context.Companies.FromSql($"SELECT * FROM companies FOR UPDATE").SingleAsync(cancellationToken);

        // A query, not FindByIdAsync (which looks up by key and skips the global filter): the tenant filter and
        // Row-Level Security both leave only the accounts of the company.
        var account = await context.Accounts.SingleOrDefaultAsync(found => found.Id == accountId, cancellationToken);
        if (account is null)
        {
            return AdministrationStatus.NotFound;
        }

        if (account.IsDeactivated)
        {
            return AdministrationStatus.AlreadyDeactivated;
        }

        if (IsActiveCompanyAdmin(account) && !await AnotherActiveCompanyAdminExistsAsync(accountId, cancellationToken))
        {
            return AdministrationStatus.LastCompanyAdmin;
        }

        var now = DateTimeOffset.UtcNow;
        account.Deactivate(now);

        // The new stamp spends every session and every link the account had; saving it saves the deactivation too.
        EnsureStampWasReplaced(await users.UpdateSecurityStampAsync(account));
        context.AuditEntries.Add(AuditEntry.Create(
            companyId, actorId, now, AuditEntry.AccountDeactivated, account.Id.ToString()));
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return AdministrationStatus.Done;
    }

    /// <summary>
    /// Gives an account another role of its company, audited. When the account has a password its sessions end, so the
    /// new role rules from the first request; a pending account has none, and its invitation links stay valid.
    /// </summary>
    public async Task<AdministrationStatus> ChangeRoleAsync(Guid accountId, AccountRole role, Guid actorId, CancellationToken cancellationToken)
    {
        var companyId = tenant.TenantId ?? throw new InvalidOperationException("Administering accounts needs the company of the caller.");

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await context.Companies.FromSql($"SELECT * FROM companies FOR UPDATE").SingleAsync(cancellationToken);

        var account = await context.Accounts.SingleOrDefaultAsync(found => found.Id == accountId, cancellationToken);
        if (account is null)
        {
            return AdministrationStatus.NotFound;
        }

        if (account.IsDeactivated)
        {
            return AdministrationStatus.AlreadyDeactivated;
        }

        // Nothing to change: no sessions end and nothing is recorded.
        if (account.Role == role)
        {
            return AdministrationStatus.Done;
        }

        if (IsActiveCompanyAdmin(account) && !await AnotherActiveCompanyAdminExistsAsync(accountId, cancellationToken))
        {
            return AdministrationStatus.LastCompanyAdmin;
        }

        var previous = account.Role;
        account.ChangeRole(role);
        context.AuditEntries.Add(AuditEntry.Create(
            companyId, actorId, DateTimeOffset.UtcNow, AuditEntry.AccountRoleChanged, account.Id.ToString(), previous.ToString(), role.ToString()));

        if (account.PasswordHash is not null)
        {
            // Saving the new stamp saves the role and its entry too.
            EnsureStampWasReplaced(await users.UpdateSecurityStampAsync(account));
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return AdministrationStatus.Done;
    }

    // Identity answers a failure instead of throwing. Going on would answer "done" while the old sessions stay open,
    // so the change is abandoned (the transaction is not committed) and the caller sees an error.
    private static void EnsureStampWasReplaced(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "The sessions of the account could not be ended: " + string.Join(" ", result.Errors.Select(error => error.Code)));
        }
    }

    // Active means it can act: it has a password, and it was not deactivated.
    private static bool IsActiveCompanyAdmin(Account account) =>
        account.Role == AccountRole.CompanyAdmin && account.PasswordHash is not null && !account.IsDeactivated;

    private Task<bool> AnotherActiveCompanyAdminExistsAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.Accounts.AnyAsync(
            other => other.Id != accountId
                && other.Role == AccountRole.CompanyAdmin
                && other.PasswordHash != null
                && other.DeactivatedAt == null,
            cancellationToken);
}

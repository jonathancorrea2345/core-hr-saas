using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CoreHr.Infrastructure.Accounts;

public sealed class SignInService(
    AccountTenantLookup tenantLookup,
    MutableTenantContext tenant,
    UserManager<Account> users,
    IPasswordHasher<Account> hasher,
    IOptions<IdentityOptions> options,
    CoreHrDbContext context)
{
    // Verified when the account does not exist, so a missing account takes as long as a wrong password.
    private static readonly string DummyHash = new PasswordHasher<Account>().HashPassword(null!, "dummy-password");

    /// <returns>The account, or null for any rejection; the caller must not tell the reasons apart.</returns>
    public async Task<Account?> SignInAsync(string email, string password, CancellationToken cancellationToken)
    {
        email = email.Trim();

        // The company is not known yet: find it, then act for it so Row-Level Security lets the account through.
        tenant.TenantId = await tenantLookup.FindAsync(email, cancellationToken);

        var account = await users.FindByEmailAsync(email);

        // Always verify a password, whatever the rejection will be, so the time never tells the cases apart.
        var passwordIsCorrect = hasher.VerifyHashedPassword(account!, account?.PasswordHash ?? DummyHash, password)
            != PasswordVerificationResult.Failed;

        if (account is null
            || account.IsDeactivated
            || !await CompanyAllowsSignInAsync(account, cancellationToken)
            || await users.IsLockedOutAsync(account))
        {
            return null;
        }

        if (!passwordIsCorrect)
        {
            await RegisterFailedAttemptAsync(account, cancellationToken);
            return null;
        }

        await ResetFailedAttemptsAsync(account, cancellationToken);

        return account;
    }

    /// <summary>Forgets the failed attempts of an account that just proved its password.</summary>
    public Task<int> ResetFailedAttemptsAsync(Account account, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"UPDATE accounts SET access_failed_count = 0 WHERE id = {account.Id} AND access_failed_count <> 0",
            cancellationToken);

    private async Task<bool> CompanyAllowsSignInAsync(Account account, CancellationToken cancellationToken)
    {
        if (account.TenantId is not { } companyId)
        {
            return true;
        }

        var company = await context.Companies.SingleOrDefaultAsync(c => c.Id == companyId, cancellationToken);

        return company is { Status: CompanyStatus.Active };
    }

    // One statement, so parallel wrong passwords cannot overwrite each other's count and avoid the lock.
    // Changing the password also proves it, so a wrong one there counts the same as a wrong one at sign-in.
    public Task<int> RegisterFailedAttemptAsync(Account account, CancellationToken cancellationToken)
    {
        var lockout = options.Value.Lockout;
        var limit = lockout.MaxFailedAccessAttempts;
        var lockedUntil = DateTimeOffset.UtcNow + lockout.DefaultLockoutTimeSpan;

        return context.Database.ExecuteSqlAsync(
            $"""
            UPDATE accounts SET
                lockout_end = CASE WHEN access_failed_count + 1 >= {limit} THEN {lockedUntil} ELSE lockout_end END,
                access_failed_count = CASE WHEN access_failed_count + 1 >= {limit} THEN 0 ELSE access_failed_count + 1 END
            WHERE id = {account.Id}
            """,
            cancellationToken);
    }
}

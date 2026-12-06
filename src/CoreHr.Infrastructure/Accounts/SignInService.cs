using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Infrastructure.Accounts;

public sealed class SignInService(
    AccountTenantLookup tenantLookup,
    MutableTenantContext tenant,
    UserManager<Account> users,
    CoreHrDbContext context)
{
    // Checked when the account does not exist, so a missing account takes as long as a wrong password.
    private static readonly string DummyHash = new PasswordHasher<Account>().HashPassword(null!, "dummy-password");

    /// <returns>The account, or null for any rejection; the caller must not tell the reasons apart.</returns>
    public async Task<Account?> SignInAsync(string email, string password, CancellationToken cancellationToken)
    {
        email = email.Trim();

        // The company is not known yet: find it, then act for it so Row-Level Security lets the account through.
        tenant.TenantId = await tenantLookup.FindAsync(email, cancellationToken);

        var account = await users.FindByEmailAsync(email);
        if (account is null)
        {
            new PasswordHasher<Account>().VerifyHashedPassword(null!, DummyHash, password);
            return null;
        }

        if (account.TenantId is { } companyId)
        {
            var company = await context.Companies.SingleOrDefaultAsync(c => c.Id == companyId, cancellationToken);
            if (company is null || company.Status != CompanyStatus.Active)
            {
                return null;
            }
        }

        if (await users.IsLockedOutAsync(account))
        {
            return null;
        }

        if (!await users.CheckPasswordAsync(account, password))
        {
            // Counts the failure and locks the account when it reaches the limit.
            await users.AccessFailedAsync(account);
            return null;
        }

        await users.ResetAccessFailedCountAsync(account);

        return account;
    }
}

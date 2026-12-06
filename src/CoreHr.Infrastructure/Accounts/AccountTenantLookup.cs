using CoreHr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Infrastructure.Accounts;

/// <summary>
/// Finds the company of an email before sign-in, when no company is known yet. It is the only query that
/// crosses companies, and it returns nothing but the company id.
/// </summary>
public sealed class AccountTenantLookup(CoreHrDbContext context)
{
    /// <returns>The company id, or null when the email is unknown or belongs to the Platform Admin.</returns>
    public async Task<Guid?> FindAsync(string email, CancellationToken cancellationToken)
    {
        var normalizedEmail = email.Trim().ToUpperInvariant();

        var result = await context.Database
            .SqlQuery<Guid?>($"SELECT find_account_tenant({normalizedEmail}) AS \"Value\"")
            .ToListAsync(cancellationToken);

        return result.Single();
    }
}

using CoreHr.Domain.Accounts;
using Microsoft.AspNetCore.Identity;

namespace CoreHr.Infrastructure.Accounts;

/// <summary>A person who can sign in. It belongs to one company, except the Platform Admin.</summary>
public sealed class Account : IdentityUser<Guid>
{
    // For EF Core.
    private Account()
    {
    }

    public Guid? TenantId { get; private set; }

    public AccountRole Role { get; private set; }

    /// <summary>True while the account still has a password that someone else defined.</summary>
    public bool MustChangePassword { get; private set; }

    /// <summary>Called once the person has replaced the password someone else defined.</summary>
    public void PasswordWasChanged() => MustChangePassword = false;

    public static Account Create(string email, AccountRole role, Guid? tenantId, bool mustChangePassword = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        if (role.BelongsToCompany() != tenantId.HasValue)
        {
            throw new ArgumentException(
                role.BelongsToCompany()
                    ? "An account with this role belongs to a company."
                    : "The Platform Admin belongs to no company.",
                nameof(tenantId));
        }

        // The email is the user name, so it is unique across all companies.
        var normalized = email.Trim().ToLowerInvariant();

        return new Account
        {
            Id = Guid.CreateVersion7(),
            UserName = normalized,
            NormalizedUserName = normalized.ToUpperInvariant(),
            Email = normalized,
            NormalizedEmail = normalized.ToUpperInvariant(),
            SecurityStamp = Guid.NewGuid().ToString("N"),
            LockoutEnabled = true,
            TenantId = tenantId,
            Role = role,
            MustChangePassword = mustChangePassword,
        };
    }
}

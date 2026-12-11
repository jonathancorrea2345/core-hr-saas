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

    /// <summary>The employee of its company this account belongs to, or null while none is known.</summary>
    public Guid? EmployeeId { get; private set; }

    /// <summary>Ties the account to its employee. It is tied once: the work email may change later without moving the tie.</summary>
    public void LinkTo(Guid employeeId)
    {
        if (EmployeeId is not null)
        {
            throw new InvalidOperationException("The account is already linked to an employee.");
        }

        EmployeeId = employeeId;
    }

    /// <summary>True while the account still has a password that someone else defined.</summary>
    public bool MustChangePassword { get; private set; }

    /// <summary>Called once the person has replaced the password someone else defined.</summary>
    public void PasswordWasChanged() => MustChangePassword = false;

    /// <summary>When the account was deactivated, or null while it is not. A deactivation is final: nothing undoes it.</summary>
    public DateTimeOffset? DeactivatedAt { get; private set; }

    public bool IsDeactivated => DeactivatedAt is not null;

    /// <summary>Deactivates the account for good. It cannot be deactivated twice.</summary>
    public void Deactivate(DateTimeOffset at)
    {
        if (IsDeactivated)
        {
            throw new InvalidOperationException("The account is already deactivated.");
        }

        DeactivatedAt = at.ToUniversalTime();
    }

    /// <summary>
    /// Removes the email and the password of a deactivated account, for good. The account stays, as the audit names it, and
    /// its old email is free for a new one.
    /// </summary>
    public void Anonymize()
    {
        if (!IsDeactivated)
        {
            throw new InvalidOperationException("Only a deactivated account can be anonymized.");
        }

        // Of its own, so no two collide, and in a domain that never receives mail.
        var address = $"anon-{Id:N}@anonymized.invalid";
        UserName = Email = address;
        NormalizedUserName = NormalizedEmail = address.ToUpperInvariant();
        EmailConfirmed = false;
        PasswordHash = null;
        MustChangePassword = false;

        // New stamps: sessions and mailed links die, and a change read before this one can no longer be saved.
        SecurityStamp = Guid.NewGuid().ToString("N");
        ConcurrencyStamp = Guid.NewGuid().ToString();
    }

    /// <summary>Gives the account another role of its company. The Platform Admin belongs to none, so it cannot be a target.</summary>
    public void ChangeRole(AccountRole role)
    {
        if (!role.BelongsToCompany() || !Role.BelongsToCompany())
        {
            throw new ArgumentException("Only company roles can be exchanged.", nameof(role));
        }

        Role = role;
    }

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

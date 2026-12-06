namespace CoreHr.Domain.Accounts;

/// <summary>The fixed roles of an account. One account has exactly one role.</summary>
public enum AccountRole
{
    PlatformAdmin,
    CompanyAdmin,
    Hr,
    Manager,
    Employee
}

public static class AccountRoleExtensions
{
    /// <summary>Only the Platform Admin acts above the companies; every other role belongs to one.</summary>
    public static bool BelongsToCompany(this AccountRole role) => role != AccountRole.PlatformAdmin;
}

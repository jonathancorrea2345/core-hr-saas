namespace CoreHr.Contracts.Authentication;

/// <summary>
/// The authenticated account. The company name is null for the Platform Admin.
/// <paramref name="MustChangePassword"/> is true while the password was defined by someone else.
/// <paramref name="HasEmployee"/> is true when the account has an employee record of its own.
/// </summary>
public sealed record CurrentAccountResponse(
    string Email, string Role, string? CompanyName, bool MustChangePassword = false, bool HasEmployee = false);

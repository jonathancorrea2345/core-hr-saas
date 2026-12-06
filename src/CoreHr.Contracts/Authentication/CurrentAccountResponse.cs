namespace CoreHr.Contracts.Authentication;

/// <summary>The authenticated account. The company name is null for the Platform Admin.</summary>
public sealed record CurrentAccountResponse(string Email, string Role, string? CompanyName);

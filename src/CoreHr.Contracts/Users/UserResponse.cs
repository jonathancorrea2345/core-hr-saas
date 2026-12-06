namespace CoreHr.Contracts.Users;

/// <summary>An account of the company. The status is <c>Pending</c> until the person defines a password, then <c>Active</c>.</summary>
public sealed record UserResponse(Guid Id, string Email, string Role, string Status);

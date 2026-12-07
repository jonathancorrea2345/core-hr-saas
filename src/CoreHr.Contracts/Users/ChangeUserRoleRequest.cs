namespace CoreHr.Contracts.Users;

/// <summary>The new role of an account, by name: CompanyAdmin, Hr, Manager or Employee.</summary>
public sealed record ChangeUserRoleRequest(string Role);

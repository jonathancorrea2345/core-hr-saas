namespace CoreHr.Contracts.Users;

/// <summary>The email of the person to invite and the role of the account, by name: CompanyAdmin, Hr, Manager or Employee.</summary>
public sealed record InviteUserRequest(string Email, string Role);

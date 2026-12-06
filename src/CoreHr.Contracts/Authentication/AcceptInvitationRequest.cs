namespace CoreHr.Contracts.Authentication;

/// <summary>The email and the code of the invitation link that was mailed, with the password to define.</summary>
public sealed record AcceptInvitationRequest(string Email, string Token, string NewPassword);

namespace CoreHr.Contracts.Authentication;

/// <summary>The email and the code of the link that was mailed, with the password to define.</summary>
public sealed record ResetPasswordRequest(string Email, string Token, string NewPassword);

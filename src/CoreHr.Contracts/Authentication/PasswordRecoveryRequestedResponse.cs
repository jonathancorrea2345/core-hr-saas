namespace CoreHr.Contracts.Authentication;

/// <summary>The same answer whether or not the account exists.</summary>
public sealed record PasswordRecoveryRequestedResponse(string Message);

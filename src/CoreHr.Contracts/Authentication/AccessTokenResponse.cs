namespace CoreHr.Contracts.Authentication;

/// <summary>The token of a session, as the sign-in and the password change answer it. The lifetime is in seconds.</summary>
public sealed record AccessTokenResponse(string TokenType, string AccessToken, int ExpiresIn);

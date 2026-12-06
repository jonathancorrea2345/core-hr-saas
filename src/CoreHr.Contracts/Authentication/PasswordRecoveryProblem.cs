namespace CoreHr.Contracts.Authentication;

/// <summary>What the API answers, as the title of a 400, to a recovery link that is false, used, expired or of no account.</summary>
public static class PasswordRecoveryProblem
{
    public const string InvalidLinkTitle = "The link is invalid or expired.";
}

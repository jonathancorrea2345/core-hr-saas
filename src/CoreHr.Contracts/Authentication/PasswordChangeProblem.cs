namespace CoreHr.Contracts.Authentication;

/// <summary>What the API answers, as the title of a 403, to an account that still has to change its initial password.</summary>
public static class PasswordChangeProblem
{
    public const string Title = "You must change your password before doing anything else.";
}

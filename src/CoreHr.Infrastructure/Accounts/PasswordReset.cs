namespace CoreHr.Infrastructure.Accounts;

public enum PasswordResetOutcome
{
    Done,
    InvalidLink,
    PasswordRejected,
}

/// <param name="Outcome">What happened.</param>
/// <param name="Reasons">Why the password was rejected; empty otherwise.</param>
public sealed record PasswordReset(PasswordResetOutcome Outcome, IReadOnlyList<string> Reasons);

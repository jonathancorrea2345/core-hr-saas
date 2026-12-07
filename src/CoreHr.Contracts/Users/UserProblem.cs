namespace CoreHr.Contracts.Users;

/// <summary>The titles of the conflicts the API answers when an account cannot be changed, so a client can tell them apart.</summary>
public static class UserProblem
{
    public const string LastCompanyAdminTitle = "A company must keep at least one active Company Admin.";

    public const string DeactivatedTitle = "The account is deactivated.";
}

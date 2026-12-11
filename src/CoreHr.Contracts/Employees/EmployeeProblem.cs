namespace CoreHr.Contracts.Employees;

/// <summary>The titles of the problems the API answers, so a client can tell them apart without guessing at texts.</summary>
public static class EmployeeProblem
{
    /// <summary>The answer also lists each invalid field by name.</summary>
    public const string InvalidTitle = "The employee data is not valid.";

    public const string DuplicateDocumentTitle = "Another employee already has this document.";

    public const string DuplicateWorkEmailTitle = "Another employee already has this work email.";

    public const string StaleTitle = "The employee was changed by someone else.";

    public const string PhotoNotAnImageTitle = "The photo must be a JPEG or PNG image.";

    public const string PhotoTooLargeTitle = "The photo is larger than 500 KB.";

    public const string ReportingCycleTitle = "The manager cannot be the employee or someone who reports to them.";

    public const string NotFoundTitle = "The employee does not exist.";

    /// <summary>The employee already left, so they cannot be edited, terminated again or named as a manager.</summary>
    public const string TerminatedTitle = "The employee already left the company.";

    /// <summary>The employee is active, so there is nothing to rehire.</summary>
    public const string NotTerminatedTitle = "The employee has not left the company.";

    /// <summary>The employee was anonymized, so they cannot be rehired or anonymized again.</summary>
    public const string AnonymizedTitle = "The employee was anonymized.";

    /// <summary>A Company Admin must deactivate the account, or change its role, before the employee can be anonymized.</summary>
    public const string PrivilegedAccountTitle = "The employee has an active HR or Company Admin account.";
}

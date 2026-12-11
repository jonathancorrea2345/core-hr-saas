namespace CoreHr.Contracts.Employees;

/// <summary>What the API accepts as a file to import, for the places that check it before sending.</summary>
public static class EmployeeImportLimits
{
    /// <summary>The largest file accepted: 1 MB.</summary>
    public const int MaxBytes = 1024 * 1024;
}

namespace CoreHr.Contracts.Employees;

/// <summary>What the API accepts as the photo of an employee, for the places that check it before sending.</summary>
public static class PhotoLimits
{
    /// <summary>The largest photo accepted: 500 KB.</summary>
    public const int MaxBytes = 500 * 1024;
}

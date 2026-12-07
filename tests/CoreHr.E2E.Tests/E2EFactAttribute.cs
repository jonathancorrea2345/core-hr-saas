namespace CoreHr.E2E.Tests;

/// <summary>A test that needs a running application; it is skipped when E2E_BASE_URL is not set.</summary>
public sealed class E2EFactAttribute : FactAttribute
{
    public const string BaseUrlVariable = "E2E_BASE_URL";

    public E2EFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(BaseUrlVariable)))
        {
            Skip = $"Set {BaseUrlVariable} to a running application to run the end-to-end tests.";
        }
    }
}

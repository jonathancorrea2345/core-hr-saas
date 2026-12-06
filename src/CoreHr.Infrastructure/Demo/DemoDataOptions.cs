namespace CoreHr.Infrastructure.Demo;

public sealed class DemoDataOptions
{
    public bool Enabled { get; set; }

    public string? PlatformAdminPassword { get; set; }

    /// <summary>Shared by the Company Admins of the demo companies.</summary>
    public string? CompanyPassword { get; set; }
}

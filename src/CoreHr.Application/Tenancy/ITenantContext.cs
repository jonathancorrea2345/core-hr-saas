namespace CoreHr.Application.Tenancy;

/// <summary>The company the current operation acts for, taken from the authenticated user.</summary>
public interface ITenantContext
{
    /// <summary>Null when there is no tenant; no tenant-owned data is then accessible.</summary>
    Guid? TenantId { get; }
}

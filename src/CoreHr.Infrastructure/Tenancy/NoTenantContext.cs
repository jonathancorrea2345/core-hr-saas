using CoreHr.Application.Tenancy;

namespace CoreHr.Infrastructure.Tenancy;

/// <summary>For work that acts for no company, such as running the EF Core tools.</summary>
public sealed class NoTenantContext : ITenantContext
{
    public Guid? TenantId => null;
}

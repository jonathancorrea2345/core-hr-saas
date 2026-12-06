using CoreHr.Application.Tenancy;

namespace CoreHr.Infrastructure.Tenancy;

/// <summary>
/// The company of the current request. It is set once, from the authenticated account, or by sign-in
/// itself, which has to find the account before it knows the company.
/// </summary>
public sealed class MutableTenantContext : ITenantContext
{
    public Guid? TenantId { get; set; }
}

using CoreHr.Infrastructure.Tenancy;

namespace CoreHr.Api.Authentication;

/// <summary>Acts for the company of the authenticated account; nothing else can choose the company.</summary>
internal static class TenantFromTokenMiddleware
{
    public static IApplicationBuilder UseTenantFromToken(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var claim = context.User.FindFirst(AuthenticationEndpoints.TenantClaim)?.Value;
            if (Guid.TryParse(claim, out var tenantId))
            {
                context.RequestServices.GetRequiredService<MutableTenantContext>().TenantId = tenantId;
            }

            await next();
        });
}

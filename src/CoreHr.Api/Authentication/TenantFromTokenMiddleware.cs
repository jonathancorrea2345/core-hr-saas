using CoreHr.Domain.Accounts;
using CoreHr.Infrastructure.Tenancy;

namespace CoreHr.Api.Authentication;

/// <summary>Acts for the company of the authenticated account; nothing else can choose the company.</summary>
internal static class TenantFromTokenMiddleware
{
    public static IApplicationBuilder UseTenantFromToken(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (context.User.Identity?.IsAuthenticated == true)
            {
                var hasCompany = Guid.TryParse(context.User.FindFirst(AuthenticationEndpoints.TenantClaim)?.Value, out var tenantId);
                var belongsToCompany = !Enum.TryParse<AccountRole>(context.User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value, out var role)
                    || role.BelongsToCompany();

                // A company role without a company would act as the Platform Admin, who sees accounts of no company.
                if (belongsToCompany && !hasCompany)
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return;
                }

                if (hasCompany)
                {
                    context.RequestServices.GetRequiredService<MutableTenantContext>().TenantId = tenantId;
                }
            }

            await next();
        });
}

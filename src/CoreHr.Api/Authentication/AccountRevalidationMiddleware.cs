using System.Security.Claims;
using CoreHr.Contracts.Authentication;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Api.Authentication;

/// <summary>Marks the endpoints an account may use while it still has to replace its initial password.</summary>
internal sealed class AllowWhenPasswordChangePending
{
    public static readonly AllowWhenPasswordChangePending Instance = new();

    private AllowWhenPasswordChangePending()
    {
    }
}

/// <summary>
/// A token stays valid for an hour, but the account behind it may not. Each authenticated request checks that the
/// account still exists and that its company is not suspended, and blocks an account that must still change the
/// password it was given. It runs after the company is set, so Row-Level Security applies to these reads.
/// </summary>
internal static class AccountRevalidationMiddleware
{
    public static IApplicationBuilder UseAccountRevalidation(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            // An anonymous endpoint, such as sign-in, must work even when the client still sends an old token.
            if (context.User.Identity?.IsAuthenticated != true
                || context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            {
                await next();
                return;
            }

            var db = context.RequestServices.GetRequiredService<CoreHrDbContext>();
            var cancellationToken = context.RequestAborted;

            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            var account = await db.Accounts
                .Where(a => a.Id == accountId)
                .Select(a => new { a.Role, a.MustChangePassword, a.SecurityStamp, a.DeactivatedAt })
                .SingleOrDefaultAsync(cancellationToken);

            // A token issued before the last password change, or with no stamp at all, is not accepted.
            var tokenStamp = context.User.FindFirstValue(AuthenticationEndpoints.SecurityStampClaim);

            if (account is null
                || account.DeactivatedAt is not null
                || string.IsNullOrEmpty(tokenStamp)
                || !string.Equals(tokenStamp, account.SecurityStamp, StringComparison.Ordinal)
                || !await CompanyAllowsRequestsAsync(db, account.Role, cancellationToken))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            // An unmatched route has no endpoint and ends as a 404; it exposes nothing to block.
            var endpoint = context.GetEndpoint();
            if (account.MustChangePassword
                && endpoint is not null
                && endpoint.Metadata.GetMetadata<AllowWhenPasswordChangePending>() is null)
            {
                await Results.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: PasswordChangeProblem.Title)
                    .ExecuteAsync(context);
                return;
            }

            await next();
        });

    // The tenant filter leaves only the company of the account, so no id is needed here.
    private static async Task<bool> CompanyAllowsRequestsAsync(
        CoreHrDbContext db,
        AccountRole role,
        CancellationToken cancellationToken)
    {
        if (!role.BelongsToCompany())
        {
            return true;
        }

        var status = await db.Companies.Select(company => (CompanyStatus?)company.Status).SingleOrDefaultAsync(cancellationToken);

        return status is CompanyStatus.Active;
    }
}

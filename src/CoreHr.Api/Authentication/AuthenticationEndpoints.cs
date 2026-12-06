using System.Security.Claims;
using CoreHr.Contracts.Authentication;
using CoreHr.Infrastructure.Accounts;
using Microsoft.AspNetCore.Authentication.BearerToken;
using CoreHr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Api.Authentication;

internal static class AuthenticationEndpoints
{
    public const string TenantClaim = "tenant_id";

    public static void MapAuthentication(this IEndpointRouteBuilder app)
    {
        app.MapPost("/auth/login", LoginAsync).AllowAnonymous();
        app.MapGet("/auth/me", CurrentAccountAsync).RequireAuthorization();
    }

    private static async Task<IResult> CurrentAccountAsync(
        ClaimsPrincipal user,
        CoreHrDbContext context,
        CancellationToken cancellationToken)
    {
        // The tenant filter and Row-Level Security leave only the company of the authenticated account.
        var companyName = await context.Companies.Select(company => company.Name).SingleOrDefaultAsync(cancellationToken);

        return Results.Ok(new CurrentAccountResponse(
            user.FindFirstValue(ClaimTypes.Email)!,
            user.FindFirstValue(ClaimTypes.Role)!,
            companyName));
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        SignInService signIn,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Email and password are required.");
        }

        var account = await signIn.SignInAsync(request.Email, request.Password, cancellationToken);
        if (account is null)
        {
            // The same answer for every rejection, so it never reveals whether the account exists.
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "The credentials are not valid.");
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new(ClaimTypes.Email, account.Email!),
            new(ClaimTypes.Role, account.Role.ToString()),
        };
        if (account.TenantId is { } tenantId)
        {
            claims.Add(new Claim(TenantClaim, tenantId.ToString()));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, BearerTokenDefaults.AuthenticationScheme));

        return Results.SignIn(principal, authenticationScheme: BearerTokenDefaults.AuthenticationScheme);
    }
}

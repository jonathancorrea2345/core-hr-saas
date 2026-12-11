using CoreHr.Domain;
using System.Security.Claims;
using CoreHr.Contracts.Authentication;
using CoreHr.Infrastructure.Accounts;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using CoreHr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Api.Authentication;

internal static class AuthenticationEndpoints
{
    public const string TenantClaim = "tenant_id";
    public const string SecurityStampClaim = "security_stamp";

    public static void MapAuthentication(this IEndpointRouteBuilder app)
    {
        app.MapPost("/auth/login", LoginAsync).AllowAnonymous();
        app.MapPost("/auth/forgot-password", ForgotPasswordAsync).AllowAnonymous();
        app.MapPost("/auth/reset-password", ResetPasswordAsync).AllowAnonymous();
        app.MapPost("/auth/accept-invitation", AcceptInvitationAsync).AllowAnonymous();
        // An account that still has its initial password can only look at itself and replace that password.
        app.MapGet("/auth/me", CurrentAccountAsync)
            .RequireAuthorization()
            .WithMetadata(AllowWhenPasswordChangePending.Instance);
        app.MapPost("/auth/change-password", ChangePasswordAsync)
            .RequireAuthorization()
            .WithMetadata(AllowWhenPasswordChangePending.Instance);
    }

    private static async Task<IResult> CurrentAccountAsync(
        ClaimsPrincipal user,
        CoreHrDbContext context,
        CancellationToken cancellationToken)
    {
        // The tenant filter and Row-Level Security leave only the company of the authenticated account.
        var companyName = await context.Companies.Select(company => company.Name).SingleOrDefaultAsync(cancellationToken);
        var accountId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var own = await context.Accounts
            .Where(account => account.Id == accountId)
            .Select(account => new { account.MustChangePassword, HasEmployee = account.EmployeeId != null })
            .SingleOrDefaultAsync(cancellationToken);

        return Results.Ok(new CurrentAccountResponse(
            user.FindFirstValue(ClaimTypes.Email)!,
            user.FindFirstValue(ClaimTypes.Role)!,
            companyName,
            own?.MustChangePassword ?? false,
            own?.HasEmployee ?? false));
    }

    private static async Task<IResult> ChangePasswordAsync(
        ChangePasswordRequest request,
        ClaimsPrincipal user,
        UserManager<Account> users,
        SignInService signIn,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(request.CurrentPassword) || string.IsNullOrEmpty(request.NewPassword))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The current and the new password are required.");
        }

        if (request.NewPassword == request.CurrentPassword)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The new password must be different from the current one.");
        }

        var account = await users.FindByIdAsync(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (account is null)
        {
            return Results.Unauthorized();
        }

        // A session is not enough to guess the current password: wrong ones count toward the same lock as sign-in.
        // While the account is locked nothing is counted, as at sign-in, so the lock is never extended from here.
        var isLockedOut = await users.IsLockedOutAsync(account);
        if (isLockedOut || !await users.CheckPasswordAsync(account, request.CurrentPassword))
        {
            if (!isLockedOut)
            {
                await signIn.RegisterFailedAttemptAsync(account, cancellationToken);
            }

            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "The password could not be changed.",
                detail: "The current password is not correct.");
        }

        // Cleared in memory first so the single save that replaces the password also ends the obligation.
        // Nothing is saved when the change is rejected, so a rejection leaves the account as it was.
        account.PasswordWasChanged();
        var result = await users.ChangePasswordAsync(account, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            // Wrong current password and weak new password are told apart by the message, never by the account.
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "The password could not be changed.",
                detail: string.Join(" ", result.Errors.Select(error => error.Description)));
        }

        await signIn.ResetFailedAttemptsAsync(account, cancellationToken);

        // The change replaced the security stamp, so the token it was made with no longer works.
        // The new one carries the new stamp and lets the person carry on without signing in again.
        return Results.SignIn(CreatePrincipal(account), authenticationScheme: BearerTokenDefaults.AuthenticationScheme);
    }

    private static async Task<IResult> ForgotPasswordAsync(
        ForgotPasswordRequest request,
        PasswordRecovery recovery,
        CancellationToken cancellationToken)
    {
        if (!EmailAddresses.IsValid(request.Email))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "A valid email is required.");
        }

        await recovery.RequestAsync(request.Email, cancellationToken);

        // The same answer whether the account exists or not.
        return Results.Json(
            new PasswordRecoveryRequestedResponse("If the account exists, an email with the next steps will be sent."),
            statusCode: StatusCodes.Status202Accepted);
    }

    private static async Task<IResult> ResetPasswordAsync(
        ResetPasswordRequest request,
        PasswordRecovery recovery,
        CancellationToken cancellationToken)
    {
        var reset = await recovery.ResetAsync(request.Email, request.Token, request.NewPassword, cancellationToken);

        return reset.Outcome switch
        {
            PasswordResetOutcome.Done => Results.NoContent(),
            // The same answer for a false, used or expired code and for an unknown account.
            PasswordResetOutcome.InvalidLink => Results.Problem(
                statusCode: StatusCodes.Status400BadRequest, title: PasswordRecoveryProblem.InvalidLinkTitle),
            _ => Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "The password could not be reset.",
                detail: string.Join(" ", reset.Reasons)),
        };
    }

    private static async Task<IResult> AcceptInvitationAsync(
        AcceptInvitationRequest request,
        UserInvitations invitations,
        CancellationToken cancellationToken)
    {
        var accepted = await invitations.AcceptAsync(request.Email, request.Token, request.NewPassword, cancellationToken);

        return accepted.Outcome switch
        {
            PasswordResetOutcome.Done => Results.NoContent(),
            // The same answer for a false, used or expired code, an active account and an unknown one.
            PasswordResetOutcome.InvalidLink => Results.Problem(
                statusCode: StatusCodes.Status400BadRequest, title: PasswordRecoveryProblem.InvalidLinkTitle),
            _ => Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "The password could not be set.",
                detail: string.Join(" ", accepted.Reasons)),
        };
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

        return Results.SignIn(CreatePrincipal(account), authenticationScheme: BearerTokenDefaults.AuthenticationScheme);
    }

    /// <summary>
    /// The notifications of a session. The security stamp ties the token to the password it was issued under:
    /// when the password changes the stamp does too, and every earlier token stops being accepted.
    /// </summary>
    internal static ClaimsPrincipal CreatePrincipal(Account account)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new(ClaimTypes.Email, account.Email!),
            new(ClaimTypes.Role, account.Role.ToString()),
            new(SecurityStampClaim, account.SecurityStamp!),
        };
        if (account.TenantId is { } tenantId)
        {
            claims.Add(new Claim(TenantClaim, tenantId.ToString()));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, BearerTokenDefaults.AuthenticationScheme));
    }
}

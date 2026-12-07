using System.Security.Claims;
using CoreHr.Api.Authentication;
using CoreHr.Api.Companies;
using CoreHr.Contracts.Users;
using CoreHr.Domain.Accounts;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Api.Users;

internal static class UserEndpoints
{
    public static void MapUsers(this IEndpointRouteBuilder app)
    {
        // The company is the one of the authenticated account: the tenant filter and Row-Level Security leave
        // only that one, so nothing in the request can point at another company.
        var users = app.MapGroup("/users").RequireAuthorization(CompanyConfigurationEndpoints.CompanyAdminPolicy);

        users.MapGet("/", ListAsync);
        users.MapPost("/invitations", InviteAsync);
        users.MapPost("/{id:guid}/invitation", ResendAsync);
        users.MapPost("/{id:guid}/deactivation", DeactivateAsync);
        users.MapPut("/{id:guid}/role", ChangeRoleAsync);
    }

    private static async Task<IResult> InviteAsync(
        InviteUserRequest request,
        ClaimsPrincipal user,
        UserInvitations invitations,
        CancellationToken cancellationToken)
    {
        if (!EmailAddresses.IsValid(request.Email))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "A valid email is required.");
        }

        if (!TryParseCompanyRole(request.Role, out var role))
        {
            return InvalidRole();
        }

        var invitedBy = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await invitations.InviteAsync(request.Email.Trim(), role, invitedBy, cancellationToken);

        return result.Status switch
        {
            // The same answer whether the email has an account here or in another company.
            InviteStatus.DuplicateEmail => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: "An account with this email already exists."),
            InviteStatus.MailFailed => Results.Problem(
                statusCode: StatusCodes.Status502BadGateway,
                title: "The account was created but the invitation email could not be sent.",
                detail: "Send the invitation again from the list of users."),
            _ => Results.Created($"/users/{result.Account!.Id}", ToResponse(result.Account)),
        };
    }

    private static async Task<IResult> ListAsync(CoreHrDbContext context, CancellationToken cancellationToken)
    {
        // The tenant filter and Row-Level Security leave only the accounts of the company of the caller.
        var accounts = await context.Accounts.OrderBy(account => account.NormalizedEmail).ToListAsync(cancellationToken);

        return Results.Ok(accounts.Select(ToResponse));
    }

    private static async Task<IResult> ResendAsync(Guid id, UserInvitations invitations, CancellationToken cancellationToken) =>
        await invitations.ResendAsync(id, cancellationToken) switch
        {
            ResendStatus.Sent => Results.NoContent(),
            ResendStatus.AlreadyActive => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: "The account already has a password."),
            ResendStatus.Deactivated => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: "The account is deactivated."),
            ResendStatus.MailFailed => Results.Problem(
                statusCode: StatusCodes.Status502BadGateway, title: "The invitation email could not be sent."),
            // The same answer for an account of another company and for one that does not exist.
            _ => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "The account does not exist."),
        };

    private static async Task<IResult> DeactivateAsync(
        Guid id, ClaimsPrincipal user, UserAdministration administration, CancellationToken cancellationToken)
    {
        var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

        return Answer(await administration.DeactivateAsync(id, actorId, cancellationToken));
    }

    private static async Task<IResult> ChangeRoleAsync(
        Guid id, ChangeUserRoleRequest request, ClaimsPrincipal user, UserAdministration administration, CancellationToken cancellationToken)
    {
        if (!TryParseCompanyRole(request.Role, out var role))
        {
            return InvalidRole();
        }

        var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

        return Answer(await administration.ChangeRoleAsync(id, role, actorId, cancellationToken));
    }

    // By name, and only the roles of a company: the Platform Admin belongs to none.
    private static bool TryParseCompanyRole(string? name, out AccountRole role)
    {
        role = default;
        if (name is null || !Enum.IsDefined(typeof(AccountRole), name))
        {
            return false;
        }

        role = Enum.Parse<AccountRole>(name);

        return role.BelongsToCompany();
    }

    private static IResult InvalidRole() =>
        Results.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: "The role is not valid.",
            detail: "Use CompanyAdmin, Hr, Manager or Employee.");

    private static IResult Answer(AdministrationStatus status) =>
        status switch
        {
            AdministrationStatus.Done => Results.NoContent(),
            AdministrationStatus.AlreadyDeactivated => Results.Problem(
                statusCode: StatusCodes.Status409Conflict, title: "The account is deactivated."),
            AdministrationStatus.LastCompanyAdmin => Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "A company must keep at least one active Company Admin."),
            // The same answer for an account of another company and for one that does not exist.
            _ => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "The account does not exist."),
        };

    internal static UserResponse ToResponse(Account account) =>
        new(account.Id, account.Email!, account.Role.ToString(), StatusOf(account));

    private static string StatusOf(Account account) =>
        account.IsDeactivated ? "Deactivated" : account.PasswordHash is null ? "Pending" : "Active";
}

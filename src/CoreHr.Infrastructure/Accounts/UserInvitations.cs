using CoreHr.Application.Mail;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Auditing;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace CoreHr.Infrastructure.Accounts;

public enum InviteStatus
{
    Invited,
    DuplicateEmail,

    /// <summary>The account exists and is pending, but the mail did not leave: the invitation can be sent again.</summary>
    MailFailed,
}

public enum ResendStatus
{
    Sent,
    NotFound,
    AlreadyActive,
    Deactivated,
    MailFailed,
}

public sealed record InviteResult(InviteStatus Status, Account? Account = null);

/// <summary>Inviting people to the company of the authenticated account, who set their own password from a mailed link.</summary>
public sealed class UserInvitations(
    AccountTenantLookup tenantLookup,
    MutableTenantContext tenant,
    UserManager<Account> users,
    CoreHrDbContext context,
    IMailSender mail,
    IOptions<WebOptions> web,
    ILogger<UserInvitations> logger)
{
    internal const string Purpose = "AcceptInvitation";
    private const string UniqueViolation = "23505";

    /// <summary>Creates the pending account in the company of the caller, audits it and mails the link.</summary>
    public async Task<InviteResult> InviteAsync(string email, AccountRole role, Guid invitedBy, CancellationToken cancellationToken)
    {
        var companyId = tenant.TenantId ?? throw new InvalidOperationException("An invitation needs the company of the caller.");
        Account account;

        // The account and its audit entry are saved together, so an account never exists without its record.
        await using (var transaction = await context.Database.BeginTransactionAsync(cancellationToken))
        {
            account = Account.Create(email, role, companyId);
            try
            {
                // An anonymization holds the company too, so the employee is looked for before it or after it, never
                // in the middle: the account is never tied to someone whose data is being removed.
                await context.Companies.FromSql($"SELECT * FROM companies FOR NO KEY UPDATE").SingleAsync(cancellationToken);

                // Whoever already works there with this email is who the account is for.
                var lower = email.Trim().ToLowerInvariant();
                var employeeId = await context.Employees
                    .Where(employee => employee.WorkEmail.ToLower() == lower && employee.AnonymizedAt == null)
                    .Select(employee => (Guid?)employee.Id)
                    .SingleOrDefaultAsync(cancellationToken);
                if (employeeId is { } found && !await context.Accounts.AnyAsync(other => other.EmployeeId == found, cancellationToken))
                {
                    account.LinkTo(found);
                }

                var created = await users.CreateAsync(account);
                if (!created.Succeeded)
                {
                    // Only a taken email is a conflict; any other refusal of Identity is an error, not a duplicate.
                    return created.Errors.Any(error => error.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName))
                        ? new InviteResult(InviteStatus.DuplicateEmail)
                        : throw new InvalidOperationException("The account could not be created: " + string.Join(" ", created.Errors.Select(error => error.Code)));
                }

                context.AuditEntries.Add(AuditEntry.Create(
                    companyId, invitedBy, DateTimeOffset.UtcNow, AuditEntry.AccountInvited, account.Id.ToString(), null, role.ToString()));
                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (IsUniqueViolation(exception))
            {
                // Identity only looks for the email inside this company; the index of the database sees them all.
                return new InviteResult(InviteStatus.DuplicateEmail);
            }
        }

        return await SendAsync(account, cancellationToken)
            ? new InviteResult(InviteStatus.Invited, account)
            : new InviteResult(InviteStatus.MailFailed, account);
    }

    /// <summary>
    /// Defines the password of a pending account with the code of a mailed link. Every cause of a bad link (false,
    /// used, expired, of another account or purpose, unknown email, account that already has a password) ends as
    /// <see cref="PasswordResetOutcome.InvalidLink"/>, so none tells the others apart.
    /// </summary>
    public async Task<PasswordReset> AcceptAsync(string email, string token, string newPassword, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token) || !PasswordRecovery.TryDecode(token, out var code))
        {
            return new PasswordReset(PasswordResetOutcome.InvalidLink, []);
        }

        email = email.Trim();
        tenant.TenantId = await tenantLookup.FindAsync(email, cancellationToken);
        var account = await users.FindByEmailAsync(email);
        if (account is null
            || account.IsDeactivated
            || account.PasswordHash is not null
            || !await users.VerifyUserTokenAsync(account, InvitationTokenProviderOptions.ProviderName, Purpose, code))
        {
            return new PasswordReset(PasswordResetOutcome.InvalidLink, []);
        }

        // Nothing is saved when the password is rejected, so the link goes on working for a weak password. Adding it
        // changes the security stamp, which is what spends this link and any other pending one of the account.
        var result = await users.AddPasswordAsync(account, newPassword);

        // Two requests with the same link at once: the second finds the password already set and says what any bad link says.
        if (result.Errors.Any(error => error.Code == "UserAlreadyHasPassword"))
        {
            return new PasswordReset(PasswordResetOutcome.InvalidLink, []);
        }

        return result.Succeeded
            ? new PasswordReset(PasswordResetOutcome.Done, [])
            : new PasswordReset(PasswordResetOutcome.PasswordRejected, [.. result.Errors.Select(error => error.Description)]);
    }

    /// <summary>Mails a new link to a pending account of the company of the caller. The earlier links go on working until one is used.</summary>
    public async Task<ResendStatus> ResendAsync(Guid accountId, CancellationToken cancellationToken)
    {
        // A query, not FindByIdAsync (which looks up by key and skips the global filter): the tenant filter and
        // Row-Level Security both leave only the accounts of the company, so an account of another company is as
        // missing as one that does not exist.
        var account = await context.Accounts.SingleOrDefaultAsync(found => found.Id == accountId, cancellationToken);
        if (account is null)
        {
            return ResendStatus.NotFound;
        }

        if (account.IsDeactivated)
        {
            return ResendStatus.Deactivated;
        }

        if (account.PasswordHash is not null)
        {
            return ResendStatus.AlreadyActive;
        }

        return await SendAsync(account, cancellationToken) ? ResendStatus.Sent : ResendStatus.MailFailed;
    }

    /// <returns>False when the mail could not be sent, so the caller can tell the person who invited.</returns>
    internal async Task<bool> SendAsync(Account account, CancellationToken cancellationToken)
    {
        // Only the delivery is guarded: a fault of the database or of the token keys is not "the mail did not leave",
        // and sending the administrator to retry would hide it.
        var company = await context.Companies.SingleAsync(cancellationToken);
        var code = await users.GenerateUserTokenAsync(account, InvitationTokenProviderOptions.ProviderName, Purpose);
        var (subject, body) = InvitationMessages.For(
            company.DefaultLanguage, company.Name, web.Value.LinkTo("/accept-invitation", account.Email!, code));

        try
        {
            await mail.SendAsync(new OutgoingMail(account.Email!, subject, body), cancellationToken);

            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "The invitation mail for account {AccountId} could not be sent.", account.Id);

            return false;
        }
    }

    private static bool IsUniqueViolation(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: UniqueViolation })
            {
                return true;
            }
        }

        return false;
    }
}

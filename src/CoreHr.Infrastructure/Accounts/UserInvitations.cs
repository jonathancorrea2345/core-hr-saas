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

public sealed record InviteResult(InviteStatus Status, Account? Account = null);

/// <summary>Inviting people to the company of the authenticated account, who set their own password from a mailed link.</summary>
public sealed class UserInvitations(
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
                var created = await users.CreateAsync(account);
                if (!created.Succeeded)
                {
                    return new InviteResult(InviteStatus.DuplicateEmail);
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

    /// <returns>False when the mail could not be sent, so the caller can tell the person who invited.</returns>
    internal async Task<bool> SendAsync(Account account, CancellationToken cancellationToken)
    {
        try
        {
            var company = await context.Companies.SingleAsync(cancellationToken);
            var code = await users.GenerateUserTokenAsync(account, InvitationTokenProviderOptions.ProviderName, Purpose);
            var (subject, body) = InvitationMessages.For(
                company.DefaultLanguage, company.Name, web.Value.LinkTo("/accept-invitation", account.Email!, code));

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

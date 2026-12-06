using System.Buffers.Text;
using System.Text;
using CoreHr.Application.Mail;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CoreHr.Infrastructure.Accounts;

/// <summary>Recovering a password with a link mailed to the account. The caller never learns whether the account exists.</summary>
public sealed class PasswordRecovery(
    AccountTenantLookup tenantLookup,
    MutableTenantContext tenant,
    UserManager<Account> users,
    CoreHrDbContext context,
    IMailSender mail,
    IOptions<WebOptions> web,
    ILogger<PasswordRecovery> logger)
{
    /// <summary>
    /// Mails a link when the account exists and its company is active. Nothing is said about the outcome: a missing
    /// account, a suspended company and a mail that fails to leave all end the same way for the caller.
    /// </summary>
    public async Task RequestAsync(string email, CancellationToken cancellationToken)
    {
        email = email.Trim();

        // The company is not known yet: find it, then act for it so Row-Level Security lets the account through.
        tenant.TenantId = await tenantLookup.FindAsync(email, cancellationToken);
        var account = await users.FindByEmailAsync(email);
        if (account is null)
        {
            return;
        }

        try
        {
            // The Platform Admin belongs to no company and is written to in Spanish.
            var language = "es";
            if (account.TenantId is { } companyId)
            {
                var company = await context.Companies.SingleOrDefaultAsync(c => c.Id == companyId, cancellationToken);
                if (company is not { Status: CompanyStatus.Active })
                {
                    return;
                }

                language = company.DefaultLanguage;
            }

            var code = await users.GeneratePasswordResetTokenAsync(account);
            var (subject, body) = PasswordRecoveryMessages.For(language, BuildLink(account.Email!, code));

            await mail.SendAsync(new OutgoingMail(account.Email!, subject, body), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Not told to the caller: it would reveal that the account exists. The account id is not personal data.
            logger.LogError(exception, "The password recovery mail for account {AccountId} could not be sent.", account.Id);
        }
    }

    /// <summary>
    /// Defines a new password with the code of a mailed link. A wrong, used or expired code, an unknown email and the
    /// code of another account all end as <see cref="PasswordResetOutcome.InvalidLink"/>, so none tells the others apart.
    /// </summary>
    public async Task<PasswordReset> ResetAsync(string email, string token, string newPassword, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token) || !TryDecode(token, out var code))
        {
            return new PasswordReset(PasswordResetOutcome.InvalidLink, []);
        }

        email = email.Trim();
        tenant.TenantId = await tenantLookup.FindAsync(email, cancellationToken);
        var account = await users.FindByEmailAsync(email);
        if (account is null)
        {
            return new PasswordReset(PasswordResetOutcome.InvalidLink, []);
        }

        // Cleared in memory so the single save that replaces the password also ends the obligation of an initial one.
        // Nothing is saved when the code or the password is rejected, so the link goes on working for a weak password.
        account.PasswordWasChanged();
        // The lock and the failed attempts go in the same save: whoever proved ownership of the mailbox is not locked
        // out by the attempts of someone else, and a failure cannot leave the password changed with the lock in place.
        account.LockoutEnd = null;
        account.AccessFailedCount = 0;
        var result = await users.ResetPasswordAsync(account, code, newPassword);
        if (!result.Succeeded)
        {
            return result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.InvalidToken))
                ? new PasswordReset(PasswordResetOutcome.InvalidLink, [])
                : new PasswordReset(PasswordResetOutcome.PasswordRejected, [.. result.Errors.Select(error => error.Description)]);
        }

        return new PasswordReset(PasswordResetOutcome.Done, []);
    }

    private static bool TryDecode(string token, out string code)
    {
        try
        {
            code = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(token));

            return true;
        }
        catch (FormatException)
        {
            code = "";

            return false;
        }
    }

    // The base address comes from the configuration, never from the request, so a forged Host cannot redirect the link.
    private string BuildLink(string email, string code) =>
        $"{web.Value.BaseUrl.TrimEnd('/')}/reset-password?email={Uri.EscapeDataString(email)}&token={Base64Url.EncodeToString(Encoding.UTF8.GetBytes(code))}";
}

using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CoreHr.Infrastructure.Companies;

public sealed record RegisterCompany(
    string Identifier,
    string Name,
    string TimeZone,
    string DefaultLanguage,
    string AdminEmail,
    string AdminPassword);

public enum RegistrationStatus
{
    Registered,
    Invalid,
    DuplicateIdentifier,
    DuplicateEmail,
}

/// <param name="Problem">What is wrong with the data; only set when the status is <see cref="RegistrationStatus.Invalid"/>.</param>
public sealed record RegistrationResult(RegistrationStatus Status, PlatformCompany? Company = null, string? Problem = null);

/// <summary>
/// Registers a company and its Company Admin in one transaction: either both exist or neither does.
/// The caller must have checked that the account is the Platform Admin.
/// </summary>
public sealed class CompanyRegistration(
    CoreHrDbContext context,
    MutableTenantContext tenant,
    UserManager<Account> users)
{
    private const string UniqueViolation = "23505";

    public async Task<RegistrationResult> RegisterAsync(RegisterCompany request, CancellationToken cancellationToken)
    {
        Company company;
        Account admin;
        try
        {
            company = Company.Create(
                request.Identifier, request.Name, request.TimeZone, request.DefaultLanguage, DateTimeOffset.UtcNow);

            // Built before anything is written, so a missing email or password never reaches the database.
            ArgumentException.ThrowIfNullOrEmpty(request.AdminPassword);
            admin = Account.Create(request.AdminEmail, AccountRole.CompanyAdmin, company.Id, mustChangePassword: true);
        }
        catch (ArgumentException exception)
        {
            return new RegistrationResult(RegistrationStatus.Invalid, Problem: exception.Message);
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // Creating the company is not done for any company yet; the function is what may write across them.
            tenant.TenantId = null;
            await context.Database.ExecuteSqlAsync(
                $"""
                SELECT register_company(
                    {company.Id}, {company.Identifier}, {company.Name}, {company.TimeZone}, {company.DefaultLanguage}, {company.CreatedAt})
                """,
                cancellationToken);

            // From here the Company Admin is created for the new company. The setting lasts only for this
            // transaction, so the connection goes back to the pool acting for no company.
            tenant.TenantId = company.Id;
            await context.Database.ExecuteSqlAsync(
                $"SELECT set_config('app.tenant_id', {company.Id.ToString()}, true)",
                cancellationToken);

            var created = await users.CreateAsync(admin, request.AdminPassword);
            if (!created.Succeeded)
            {
                return new RegistrationResult(
                    RegistrationStatus.Invalid,
                    Problem: string.Join(" ", created.Errors.Select(error => error.Description)));
            }

            context.AddRange(IdentityDocumentType.Defaults(company.Id, company.DefaultLanguage, company.CreatedAt));
            await context.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return new RegistrationResult(
                RegistrationStatus.Registered,
                new PlatformCompany(company.Id, company.Identifier, company.Name, company.Status.ToString(), company.CreatedAt));
        }
        catch (Exception exception) when (UniqueViolationOf(exception) is { } violation)
        {
            return new RegistrationResult(
                violation.Contains("identifier", StringComparison.OrdinalIgnoreCase)
                    ? RegistrationStatus.DuplicateIdentifier
                    : RegistrationStatus.DuplicateEmail);
        }
        finally
        {
            tenant.TenantId = null;
        }
    }

    // Identity only looks for an existing email inside the new company, which is empty, so a repeated email
    // (or identifier) is caught here, from the unique index of the database, which sees every company.
    private static string? UniqueViolationOf(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: UniqueViolation } postgres)
            {
                return postgres.ConstraintName ?? string.Empty;
            }
        }

        return null;
    }
}

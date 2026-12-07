using System.Security.Cryptography;
using System.Text;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CoreHr.Infrastructure.Demo;

/// <summary>Loads fictitious companies with their accounts, departments and positions. It can run again without duplicating anything.</summary>
public static class DemoDataSeeder
{
    private const string PlatformAdminEmail = "platform@corehr.example";

    private static readonly DemoCompany[] Companies =
    [
        new("andina-logistica", "Andina Logística S.A.", "America/Bogota", "es", "admin@andina.example",
            [new("Operaciones", ["Bodega"]), new("Administración", ["Tesorería"])],
            ["Analista de nómina", "Auxiliar de bodega", "Conductor", "Jefe de operaciones"]),
        new("harbor-analytics", "Harbor Analytics Ltd", "Europe/London", "en", "admin@harbor.example",
            [new("Engineering", ["Data Platform"]), new("People", ["Recruiting"])],
            ["Data Analyst", "Software Engineer", "Recruiter", "Engineering Manager"]),
    ];

    public static async Task SeedAsync(
        IServiceProvider services,
        DemoDataOptions options,
        bool isDevelopment,
        CancellationToken cancellationToken = default)
    {
        Validate(options, isDevelopment);

        await using var scope = services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<MutableTenantContext>();
        var context = scope.ServiceProvider.GetRequiredService<CoreHrDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();

        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(DemoDataSeeder));

        tenant.TenantId = null;
        await EnsureAccountAsync(
            context, users, logger, PlatformAdminEmail, AccountRole.PlatformAdmin, null, options.PlatformAdminPassword!);

        foreach (var demo in Companies)
        {
            // Fixed ids, so the company can be acted for before it is read, which Row-Level Security requires.
            var companyId = IdFor(demo.Identifier);
            tenant.TenantId = companyId;

            if (await EnsureCompanyAsync(context, logger, demo, companyId, cancellationToken))
            {
                await EnsureAccountAsync(
                    context, users, logger, demo.AdminEmail, AccountRole.CompanyAdmin, companyId, options.CompanyPassword!);

                await EnsureOrganizationAsync(context, demo, companyId, cancellationToken);
            }
        }
    }

    // Anything already in place, from another instance starting at the same moment or from data that is
    // not the demo, is left alone: the demo must never stop the API from starting.
    private static async Task<bool> EnsureCompanyAsync(
        CoreHrDbContext context,
        ILogger logger,
        DemoCompany demo,
        Guid companyId,
        CancellationToken cancellationToken)
    {
        if (await context.Companies.AnyAsync(cancellationToken))
        {
            return true;
        }

        try
        {
            context.Add(Company.Create(demo.Identifier, demo.Name, demo.TimeZone, demo.Language, DateTimeOffset.UtcNow, companyId));
            await context.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            context.ChangeTracker.Clear();
            if (await context.Companies.AnyAsync(cancellationToken))
            {
                return true;
            }

            logger.LogWarning(
                "The demo company {Identifier} was skipped: its identifier belongs to another company.",
                demo.Identifier);

            return false;
        }
    }

    // Looked up by name, ignoring letter case as the database does, so loading again adds only what is missing.
    private static async Task EnsureOrganizationAsync(
        CoreHrDbContext context, DemoCompany demo, Guid companyId, CancellationToken cancellationToken)
    {
        foreach (var root in demo.Departments)
        {
            var parent = await EnsureDepartmentAsync(context, companyId, root.Name, null, cancellationToken);
            foreach (var child in root.Children)
            {
                await EnsureDepartmentAsync(context, companyId, child, parent, cancellationToken);
            }
        }

        foreach (var name in demo.Positions)
        {
            if (!await context.Positions.AnyAsync(position => position.Name.ToLower() == name.ToLower(), cancellationToken))
            {
                context.Add(Position.Create(companyId, name, DateTimeOffset.UtcNow));
                await SaveUnlessPresentAsync(context, cancellationToken);
            }
        }
    }

    private static async Task<Department> EnsureDepartmentAsync(
        CoreHrDbContext context, Guid companyId, string name, Department? parent, CancellationToken cancellationToken)
    {
        var parentId = parent?.Id;
        var siblings = context.Departments.AsNoTracking()
            .Where(department => department.ParentId == parentId && department.Name.ToLower() == name.ToLower());

        if (await siblings.SingleOrDefaultAsync(cancellationToken) is { } existing)
        {
            return existing;
        }

        var created = Department.Create(companyId, name, DateTimeOffset.UtcNow, parent);
        context.Add(created);

        // When another instance saved it first, theirs is the one to hang the children from.
        return await SaveUnlessPresentAsync(context, cancellationToken)
            ? created
            : await siblings.SingleAsync(cancellationToken);
    }

    private static async Task<bool> SaveUnlessPresentAsync(CoreHrDbContext context, CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            context.ChangeTracker.Clear();

            return false;
        }
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static void Validate(DemoDataOptions options, bool isDevelopment)
    {
        Require(nameof(DemoDataOptions.PlatformAdminPassword), options.PlatformAdminPassword, PublicDemoPasswords.PlatformAdmin, isDevelopment);
        Require(nameof(DemoDataOptions.CompanyPassword), options.CompanyPassword, PublicDemoPasswords.Company, isDevelopment);
    }

    private static void Require(string setting, string? value, string publicPassword, bool isDevelopment)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"DemoData:{setting} is not configured.");
        }

        if (!isDevelopment && value == publicPassword)
        {
            throw new InvalidOperationException(
                $"DemoData:{setting} is the public development password and cannot be used outside Development.");
        }
    }

    private static async Task EnsureAccountAsync(
        CoreHrDbContext context,
        UserManager<Account> users,
        ILogger logger,
        string email,
        AccountRole role,
        Guid? companyId,
        string password)
    {
        if (await users.FindByEmailAsync(email) is not null)
        {
            return;
        }

        try
        {
            var result = await users.CreateAsync(Account.Create(email, role, companyId), password);
            if (!result.Succeeded && result.Errors.All(error => error.Code is "DuplicateEmail" or "DuplicateUserName"))
            {
                // Another instance created it between the check and now.
                logger.LogInformation("The demo account {Email} already exists.", email);
            }
            else if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"The demo account {email} could not be created: {string.Join(" ", result.Errors.Select(e => e.Description))}");
            }
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            context.ChangeTracker.Clear();
            logger.LogWarning("The demo account {Email} was skipped: the email is already used.", email);
        }
    }

    private static Guid IdFor(string identifier) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"corehr-demo:{identifier}"))[..16]);

    private sealed record DemoCompany(
        string Identifier,
        string Name,
        string TimeZone,
        string Language,
        string AdminEmail,
        DemoDepartment[] Departments,
        string[] Positions);

    private sealed record DemoDepartment(string Name, string[] Children);
}

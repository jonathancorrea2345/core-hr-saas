using System.Security.Cryptography;
using System.Text;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Companies;
using CoreHr.Domain.Employees;
using CoreHr.Domain.News;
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

/// <summary>Loads fictitious companies with their accounts, departments, positions and employees. It can run again without duplicating anything.</summary>
public static class DemoDataSeeder
{
    private const string PlatformAdminEmail = "platform@corehr.example";

    private static readonly DemoCompany[] Companies =
    [
        new("andina-logistica", "Andina Logística S.A.", "America/Bogota", "es", "admin@andina.example",
            [new("Operaciones", ["Bodega"]), new("Administración", ["Tesorería"])],
            ["Analista de nómina", "Auxiliar de bodega", "Conductor", "Jefe de operaciones"],
            "andina.example",
            [
                "Ana Gómez", "Carlos Pérez", "Luisa Fernández", "Jorge Ramírez", "María Torres", "Andrés Castro",
                "Paula Moreno", "Diego Vargas", "Camila Rojas", "Felipe Herrera", "Natalia Muñoz", "Santiago Peña",
                "Valentina Ortiz", "Julián Mendoza", "Daniela Cárdenas", "Sebastián Ñáñez", "Laura Quintero", "Mateo Salazar",
            ],
            [
                new(
                    "Bienvenidos al nuevo portal de Andina",
                    "Desde hoy las noticias de la empresa se publican aquí.\nSi encuentras algo que mejorar, cuéntaselo a tu jefe. Gracias por usarlo.",
                    DemoNewsImage.Gradient(480, 240, (0x1E, 0x3A, 0x8A), (0x38, 0xBD, 0xF8))),
                new(
                    "Encuesta de clima laboral",
                    "Cuéntanos cómo te sientes trabajando en Andina. Responde hasta el viernes en https://forms.example.com/andina-clima-2026\nGracias por tu tiempo."),
                new(
                    "Horario de fin de año",
                    "La bodega cierra el 24 y el 31 de diciembre a las 14:00.\nGracias por avisar a tus clientes."),
            ]),
        new("harbor-analytics", "Harbor Analytics Ltd", "Europe/London", "en", "admin@harbor.example",
            [new("Engineering", ["Data Platform"]), new("People", ["Recruiting"])],
            ["Data Analyst", "Software Engineer", "Recruiter", "Engineering Manager"],
            "harbor.example",
            [
                "Olivia Bennett", "James Carter", "Amelia Hughes", "Oliver Walsh", "Isla Morgan", "Harry Dawson",
                "Ava Sinclair", "George Holt", "Mia Lawson", "Noah Fletcher", "Grace Whitfield", "Leo Barnes",
                "Freya Nolan", "Arthur Pryce", "Ruby Ellison", "Oscar Radley", "Ivy Thornton", "Jacob Mercer",
            ],
            [
                new(
                    "Welcome to the new Harbor portal",
                    "Company news is now published here.\nIf you find something to improve, tell your manager. Thanks for using it.",
                    DemoNewsImage.Gradient(480, 240, (0x06, 0x4E, 0x3B), (0x34, 0xD3, 0x99))),
                new(
                    "Engagement survey",
                    "Tell us how it feels to work at Harbor. Answer by Friday at https://forms.example.com/harbor-engagement-2026\nThanks for your time."),
                new(
                    "Office hours over the holidays",
                    "The office is closed on 25 and 26 December.\nThanks for letting your clients know."),
            ]),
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
                await EnsureEmployeesAsync(context, demo, companyId, cancellationToken);
                await EnsureNewsAsync(context, demo, companyId, cancellationToken);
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
            // Saved together with the company: a company never exists without its document types.
            context.AddRange(IdentityDocumentType.Defaults(companyId, demo.Language, DateTimeOffset.UtcNow));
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

    // HR may rename, move or delete what the demo loaded. Departments are loaded only into a company that has none,
    // all in one save; positions are looked up by name, ignoring letter case as the database does.
    private static async Task EnsureOrganizationAsync(
        CoreHrDbContext context, DemoCompany demo, Guid companyId, CancellationToken cancellationToken)
    {
        // Instances starting together take turns on the company row: inserting the same departments side by side,
        // each in the order of its own ids, can deadlock, and whoever comes second finds them already there.
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockCompanyAsync(context, cancellationToken);

        if (!await context.Departments.AnyAsync(cancellationToken))
        {
            foreach (var root in demo.Departments)
            {
                var parent = Department.Create(companyId, root.Name, DateTimeOffset.UtcNow);
                context.Add(parent);
                context.AddRange(root.Children.Select(child => Department.Create(companyId, child, DateTimeOffset.UtcNow, parent)));
            }

            await context.SaveChangesAsync(cancellationToken);
        }

        foreach (var name in demo.Positions)
        {
            if (!await context.Positions.AnyAsync(position => position.Name.ToLower() == name.ToLower(), cancellationToken))
            {
                context.Add(Position.Create(companyId, name, DateTimeOffset.UtcNow));
                await context.SaveChangesAsync(cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private const int DemoSecondLevel = 4;

    // Only a company without employees gets them, all in one save, so what HR registered or edited is never touched.
    // They go into whatever departments, positions and document types the company has by then.
    private static async Task EnsureEmployeesAsync(
        CoreHrDbContext context, DemoCompany demo, Guid companyId, CancellationToken cancellationToken)
    {
        // Instances starting together take turns on the company row: inserting the same employees side by side can
        // deadlock, and whoever comes second finds them already there.
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockCompanyAsync(context, cancellationToken);
        if (await context.Employees.AnyAsync(cancellationToken))
        {
            return;
        }

        var departments = await context.Departments.OrderBy(d => d.Name).Select(d => d.Id).ToListAsync(cancellationToken);
        var positions = await context.Positions.OrderBy(p => p.Name).Select(p => p.Id).ToListAsync(cancellationToken);
        var documentTypes = await context.IdentityDocumentTypes.OrderBy(t => t.Name).Select(t => t.Id).ToListAsync(cancellationToken);
        if (departments.Count == 0 || positions.Count == 0 || documentTypes.Count == 0)
        {
            return;
        }

        // Three levels: the first employee has no manager, the next four report to them and everyone else is shared out
        // among those four. Managers come first in the list, so each one already exists and was hired earlier.
        var employees = new List<Employee>(demo.Employees.Length);
        foreach (var (index, fullName) in demo.Employees.Index())
        {
            var names = fullName.Split(' ', 2);
            var managerId = index switch
            {
                0 => (Guid?)null,
                <= DemoSecondLevel => employees[0].Id,
                _ => employees[1 + ((index - 1) % DemoSecondLevel)].Id,
            };

            employees.Add(Employee.Create(
                companyId,
                new EmployeeDetails(
                    names[0],
                    names[1],
                    documentTypes[index % documentTypes.Count],
                    $"DEMO-{index + 1:000}",
                    $"{MailboxFor(fullName)}@{demo.EmailDomain}",
                    new DateOnly(2021, 1, 11).AddMonths(index * 3),
                    positions[index % positions.Count],
                    departments[index % departments.Count],
                    ManagerId: managerId),
                DateTimeOffset.UtcNow));
        }

        var departmentsById = await context.Departments.AsNoTracking().ToDictionaryAsync(d => d.Id, cancellationToken);
        var positionNames = await context.Positions.ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
        context.AddRange(employees);
        context.AddRange(employees.Select(employee => EmployeeAssignment.Initial(
            companyId,
            employee.Id,
            employee.HireDate,
            new EmploymentSituation(
                employee.PositionId!.Value,
                positionNames[employee.PositionId!.Value],
                employee.DepartmentId!.Value,
                Department.PathOf(employee.DepartmentId!.Value, departmentsById),
                employee.ManagerId))));

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    // Only a company without news gets them, all in one save, so what the admin edited is never touched and neither is a
    // news the admin deleted while others remain. A company whose news were all deleted has none, so it gets them again.
    private static async Task EnsureNewsAsync(
        CoreHrDbContext context, DemoCompany demo, Guid companyId, CancellationToken cancellationToken)
    {
        // Instances starting together take turns on the company row, and whoever comes second finds the news already there.
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockCompanyAsync(context, cancellationToken);
        if (await context.NewsItems.AnyAsync(cancellationToken))
        {
            return;
        }

        // The first one is the newest, a day apart, as the list shows them.
        var now = DateTimeOffset.UtcNow;
        foreach (var (index, news) in demo.News.Index())
        {
            var item = NewsItem.Create(companyId, news.Title, news.Body, now.AddDays(-index));
            context.Add(item);
            if (news.Image is { } image)
            {
                context.Add(NewsImage.Create(companyId, item.Id, NewsImage.Png, image, now));
            }
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    // Row-Level Security leaves only the row of the company being acted for, so this takes turns on that one.
    private static async Task LockCompanyAsync(CoreHrDbContext context, CancellationToken cancellationToken) =>
        await context.Database.ExecuteSqlAsync($"SELECT id FROM companies FOR NO KEY UPDATE", cancellationToken);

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

    // Decomposing a letter with an accent leaves the plain letter, which is all an address keeps here.
    private static string MailboxFor(string fullName) =>
        string.Concat(fullName.Normalize(NormalizationForm.FormD).Where(char.IsAscii)).ToLowerInvariant().Replace(' ', '.');

    private static Guid IdFor(string identifier) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"corehr-demo:{identifier}"))[..16]);

    private sealed record DemoCompany(
        string Identifier,
        string Name,
        string TimeZone,
        string Language,
        string AdminEmail,
        DemoDepartment[] Departments,
        string[] Positions,
        string EmailDomain,
        string[] Employees,
        DemoNews[] News);

    /// <param name="Image">The picture of the news, when it has one.</param>
    private sealed record DemoNews(string Title, string Body, byte[]? Image = null);

    private sealed record DemoDepartment(string Name, string[] Children);
}

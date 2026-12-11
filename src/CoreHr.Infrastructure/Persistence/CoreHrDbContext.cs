using CoreHr.Application.Tenancy;
using CoreHr.Domain.Auditing;
using CoreHr.Domain.Companies;
using CoreHr.Domain.Employees;
using CoreHr.Domain.News;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace CoreHr.Infrastructure.Persistence;

public sealed class CoreHrDbContext(DbContextOptions<CoreHrDbContext> options, ITenantContext tenant)
    : IdentityUserContext<Account, Guid>(options)
{
    private Guid? CurrentTenantId => tenant.TenantId;

    public DbSet<Company> Companies => Set<Company>();

    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<Department> Departments => Set<Department>();

    public DbSet<Position> Positions => Set<Position>();

    public DbSet<IdentityDocumentType> IdentityDocumentTypes => Set<IdentityDocumentType>();

    public DbSet<Employee> Employees => Set<Employee>();

    public DbSet<EmployeeAssignment> EmployeeAssignments => Set<EmployeeAssignment>();

    public DbSet<EmployeeTermination> EmployeeTerminations => Set<EmployeeTermination>();

    public DbSet<EmployeePhoto> EmployeePhotos => Set<EmployeePhoto>();

    public DbSet<NewsItem> NewsItems => Set<NewsItem>();

    public DbSet<NewsImage> NewsImages => Set<NewsImage>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        // The tenant is set when EF opens the connection. A connection supplied from outside may already
        // be open, carrying another tenant, and EF would never run the interceptor on it.
        if (optionsBuilder.Options.Extensions.OfType<RelationalOptionsExtension>().Any(extension => extension.Connection is not null))
        {
            throw new InvalidOperationException(
                "CoreHrDbContext must open its own connection so the tenant can be set; use a connection string.");
        }

        optionsBuilder.AddInterceptors(new TenantConnectionInterceptor(tenant));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CoreHrDbContext).Assembly);

        // Claims, external logins and tokens are not used, so they get no tables (they would have no tenant).
        modelBuilder.Ignore<IdentityUserClaim<Guid>>();
        modelBuilder.Ignore<IdentityUserLogin<Guid>>();
        modelBuilder.Ignore<IdentityUserToken<Guid>>();

        // Every tenant-owned entity needs a filter here and a Row-Level Security policy in its migration.
        // A company is its own tenant.
        modelBuilder.Entity<Company>().HasQueryFilter(company => company.Id == CurrentTenantId);
        modelBuilder.Entity<Account>().HasQueryFilter(account => account.TenantId == CurrentTenantId);
        modelBuilder.Entity<Department>().HasQueryFilter(department => department.TenantId == CurrentTenantId);
        modelBuilder.Entity<Position>().HasQueryFilter(position => position.TenantId == CurrentTenantId);
        modelBuilder.Entity<IdentityDocumentType>().HasQueryFilter(type => type.TenantId == CurrentTenantId);
        modelBuilder.Entity<Employee>().HasQueryFilter(employee => employee.TenantId == CurrentTenantId);
        modelBuilder.Entity<EmployeeAssignment>().HasQueryFilter(entry => entry.TenantId == CurrentTenantId);
        modelBuilder.Entity<EmployeeTermination>().HasQueryFilter(termination => termination.TenantId == CurrentTenantId);
        modelBuilder.Entity<EmployeePhoto>().HasQueryFilter(photo => photo.TenantId == CurrentTenantId);
        modelBuilder.Entity<NewsItem>().HasQueryFilter(news => news.TenantId == CurrentTenantId);
        modelBuilder.Entity<NewsImage>().HasQueryFilter(image => image.TenantId == CurrentTenantId);
        modelBuilder.Entity<AuditEntry>().HasQueryFilter(entry => entry.TenantId == CurrentTenantId);
    }
}

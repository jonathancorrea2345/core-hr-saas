using CoreHr.Application.Tenancy;
using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace CoreHr.Infrastructure.Persistence;

public sealed class CoreHrDbContext(DbContextOptions<CoreHrDbContext> options, ITenantContext tenant)
    : DbContext(options)
{
    private Guid? CurrentTenantId => tenant.TenantId;

    public DbSet<Company> Companies => Set<Company>();

    public DbSet<Department> Departments => Set<Department>();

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
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CoreHrDbContext).Assembly);

        // Every tenant-owned entity needs a filter here and a Row-Level Security policy in its migration.
        // A company is its own tenant.
        modelBuilder.Entity<Company>().HasQueryFilter(company => company.Id == CurrentTenantId);
        modelBuilder.Entity<Department>().HasQueryFilter(department => department.TenantId == CurrentTenantId);
    }
}

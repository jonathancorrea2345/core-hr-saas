using CoreHr.Application.Tenancy;
using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Infrastructure.Persistence;

public sealed class CoreHrDbContext(DbContextOptions<CoreHrDbContext> options, ITenantContext tenant)
    : DbContext(options)
{
    private Guid? CurrentTenantId => tenant.TenantId;

    public DbSet<Company> Companies => Set<Company>();

    public DbSet<Department> Departments => Set<Department>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.AddInterceptors(new TenantConnectionInterceptor(tenant));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CoreHrDbContext).Assembly);

        // Every tenant-owned entity needs a filter here and a Row-Level Security policy in its migration.
        modelBuilder.Entity<Department>().HasQueryFilter(department => department.TenantId == CurrentTenantId);
    }
}

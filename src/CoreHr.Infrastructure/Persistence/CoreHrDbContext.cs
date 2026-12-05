using CoreHr.Domain.Companies;
using CoreHr.Domain.Organization;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Infrastructure.Persistence;

public sealed class CoreHrDbContext(DbContextOptions<CoreHrDbContext> options) : DbContext(options)
{
    public DbSet<Company> Companies => Set<Company>();

    public DbSet<Department> Departments => Set<Department>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CoreHrDbContext).Assembly);
}

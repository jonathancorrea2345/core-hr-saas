using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CoreHr.Infrastructure.Persistence;

/// <summary>Used only by the EF Core tools.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<CoreHrDbContext>
{
    public CoreHrDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("COREHR_MIGRATIONS_CONNECTION")
            ?? "Host=localhost;Database=corehr;Username=corehr_migrator";

        return new CoreHrDbContext(
            new DbContextOptionsBuilder<CoreHrDbContext>().UseNpgsql(connectionString).Options,
            new NoTenantContext());
    }
}

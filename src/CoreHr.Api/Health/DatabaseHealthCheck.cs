using CoreHr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CoreHr.Api.Health;

internal sealed class DatabaseHealthCheck(CoreHrDbContext database) : IHealthCheck
{
    // A failure is left to propagate: the health check service reports it as unhealthy and logs the cause.
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        await database.Database.OpenConnectionAsync(cancellationToken);
        await database.Database.CloseConnectionAsync();

        return HealthCheckResult.Healthy();
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using RunBase.Infrastructure.Persistence;

namespace RunBase.Api.Health;

public sealed class PostgreSqlReadinessCheck(IServiceScopeFactory scopeFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetService<RunBaseDbContext>();
        if (database is null)
        {
            return HealthCheckResult.Healthy();
        }

        var pendingMigrations = await database.Database.GetPendingMigrationsAsync(cancellationToken);
        return pendingMigrations.Any()
            ? HealthCheckResult.Unhealthy("Required database migrations are pending.")
            : HealthCheckResult.Healthy();
    }
}

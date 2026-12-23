using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace Thumela.Infrastructure.Persistence;

/// <summary>
/// Readiness probe for PostgreSQL. Reports unhealthy rather than throwing, so a database outage
/// takes the instance out of rotation instead of crashing it.
/// </summary>
public sealed class DatabaseHealthCheck(NpgsqlDataSource dataSource) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var command = dataSource.CreateCommand("select 1");
            await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return HealthCheckResult.Healthy();
        }
        catch (NpgsqlException exception)
        {
            return HealthCheckResult.Unhealthy("PostgreSQL is not reachable.", exception);
        }
    }
}

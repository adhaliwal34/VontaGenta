using Dapper;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace VontaGenta.HealthChecks
{
    /// <summary>
    /// Checks that the app can sign in to the database and read a table the migrations fill, so it
    /// also fails if they haven't run or the app's role has no access to the tables.
    /// </summary>
    public class DatabaseHealthCheck(NpgsqlDataSource dataSource) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            // An exception also counts as unhealthy, and is logged
            await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
            var hasTimeZones = await connection.ExecuteScalarAsync<bool>(
                new CommandDefinition("SELECT EXISTS (SELECT 1 FROM apptimezones);", cancellationToken: cancellationToken));

            return hasTimeZones
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("The apptimezones table is empty.");
        }
    }
}

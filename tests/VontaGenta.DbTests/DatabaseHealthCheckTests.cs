using Microsoft.Extensions.Diagnostics.HealthChecks;
using VontaGenta.Data;
using VontaGenta.HealthChecks;

namespace VontaGenta.DbTests
{
    public class DatabaseHealthCheckTests(DatabaseFixture db)
    {
        [Fact]
        public async Task HealthyWhenTheAppRoleCanReadTheTables()
        {
            db.SkipIfNotConfigured();

            var result = await new DatabaseHealthCheck(db.AppDataSource)
                .CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

            Assert.Equal(HealthStatus.Healthy, result.Status);
        }

        [Fact]
        public async Task FailsWhenTheMigrationsHaveNotRun()
        {
            db.SkipIfNotConfigured();
            // The app role can sign in to this database, but it has none of the app's tables
            var connectionString = new NpgsqlConnectionStringBuilder(db.AppConnectionString) { Database = "postgres" }.ConnectionString;
            await using var dataSource = DatabaseConnection.CreateDataSource(connectionString);

            var ex = await Assert.ThrowsAsync<PostgresException>(() => new DatabaseHealthCheck(dataSource)
                .CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken));

            Assert.Equal(PostgresErrorCodes.UndefinedTable, ex.SqlState);
        }
    }
}

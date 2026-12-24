using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using VontaGenta.Data;

[assembly: AssemblyFixture(typeof(VontaGenta.DbTests.DatabaseFixture))]

namespace VontaGenta.DbTests
{
    /// <summary>
    /// A throwaway database shared by every test in the run.
    ///
    /// The server and superuser come from the standard libpq variables (PGHOST,
    /// PGPORT, PGUSER, PGPASSWORD), as in the acceptance tests. The fixture
    /// creates a database with the schema and seed data, plus a login role with
    /// the same grants as DatabaseSetup/03-app-user.sql. That role doesn't own the
    /// tables and isn't a superuser, so row level security applies to it as it
    /// does to the app in production. Everything is dropped at the end of the run.
    ///
    /// If PGUSER isn't set, nothing is created and the tests are skipped, except in
    /// CI, where they fail. Otherwise a mistake in the workflow could turn the row
    /// level security checks off without anyone noticing.
    /// </summary>
    public sealed class DatabaseFixture : IAsyncLifetime
    {
        private const string NamePrefix = "vonta_dbtest_";

        private readonly string? _adminConnectionString;
        private readonly string _appPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

        public string DatabaseName { get; }
        public string AppRole { get; }
        public bool IsConfigured => _adminConnectionString != null;

        public TestData Data { get; private set; } = null!;

        public DatabaseFixture()
        {
            var suffix = $"{DateTime.Now:yyyyMMdd_HHmmss}_{Convert.ToHexString(RandomNumberGenerator.GetBytes(3)).ToLowerInvariant()}";
            DatabaseName = NamePrefix + suffix;
            AppRole = NamePrefix + "app_" + suffix;

            var user = Environment.GetEnvironmentVariable("PGUSER");
            if (string.IsNullOrEmpty(user))
            {
                // GitHub Actions and most other CI services set CI to true
                if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("PGUSER isn't set. The database tests must not be skipped in CI.");
                return;
            }

            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = Environment.GetEnvironmentVariable("PGHOST") ?? "localhost",
                Port = int.Parse(Environment.GetEnvironmentVariable("PGPORT") ?? "5432", System.Globalization.CultureInfo.InvariantCulture),
                Username = user,
                Password = Environment.GetEnvironmentVariable("PGPASSWORD"),
                Database = "postgres",
                Pooling = false,
                Timeout = 10,
            };
            _adminConnectionString = builder.ConnectionString;
        }

        /// <summary>Connection string for the app role, which row level security applies to.</summary>
        public string AppConnectionString
        {
            get
            {
                var builder = new NpgsqlConnectionStringBuilder(AdminConnectionString(DatabaseName))
                {
                    Username = AppRole,
                    Password = _appPassword,
                    Pooling = true,
                };
                return builder.ConnectionString;
            }
        }

        /// <summary>
        /// Opens a connection as the app role. Skips the test if no server is configured.
        /// Connections with the same <paramref name="applicationName"/> share a pool.
        /// </summary>
        public async Task<NpgsqlConnection> OpenAppConnectionAsync(string? applicationName = null)
        {
            SkipIfNotConfigured();
            var builder = new NpgsqlConnectionStringBuilder(AppConnectionString) { ApplicationName = applicationName };
            var conn = new NpgsqlConnection(builder.ConnectionString);
            await conn.OpenAsync(TestContext.Current.CancellationToken);
            return conn;
        }

        /// <summary>Opens a connection as the superuser, which bypasses row level security.</summary>
        public async Task<NpgsqlConnection> OpenAdminConnectionAsync()
        {
            SkipIfNotConfigured();
            var conn = new NpgsqlConnection(AdminConnectionString(DatabaseName));
            await conn.OpenAsync(TestContext.Current.CancellationToken);
            return conn;
        }

        /// <summary>Creates the app's own unit of work, connected as the app role. Skips the test if no server is configured.</summary>
        public UnitOfWork CreateUnitOfWork()
        {
            SkipIfNotConfigured();
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:ApplicationDbContext"] = AppConnectionString,
                })
                .Build();
            return new UnitOfWork(config, NullLoggerFactory.Instance);
        }

        public void SkipIfNotConfigured()
        {
            Assert.SkipUnless(IsConfigured,
                "PGUSER isn't set. Set PGHOST, PGPORT, PGUSER and PGPASSWORD for a PostgreSQL superuser to run the database tests.");
        }

        public async ValueTask InitializeAsync()
        {
            if (!IsConfigured)
                return;

            try
            {
                await CreateDatabaseAsync();
                await using var conn = await OpenAdminConnectionAsync();
                Data = await TestData.InsertAsync(conn);
            }
            catch
            {
                await DropDatabaseAsync();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (IsConfigured)
                await DropDatabaseAsync();
        }

        private string AdminConnectionString(string database) =>
            new NpgsqlConnectionStringBuilder(_adminConnectionString) { Database = database }.ConnectionString;

        private async Task CreateDatabaseAsync()
        {
            await using (var conn = new NpgsqlConnection(AdminConnectionString("postgres")))
            {
                await conn.OpenAsync();
                await conn.ExecuteAsync($"CREATE DATABASE {DatabaseName} WITH ENCODING 'UTF8'");
                await conn.ExecuteAsync($"CREATE ROLE {AppRole} LOGIN PASSWORD '{_appPassword}'");
                await conn.ExecuteAsync($"GRANT CONNECT ON DATABASE {DatabaseName} TO {AppRole}");
            }

            var migrationsDir = Path.Combine(FindRepoRoot(), "DatabaseSetup", "migrations");
            await using (var conn = new NpgsqlConnection(AdminConnectionString(DatabaseName)))
            {
                await conn.OpenAsync();
                foreach (var script in new[] { "0001_initial_schema.sql", "0002_seed_data.sql" })
                {
                    var sql = await File.ReadAllTextAsync(Path.Combine(migrationsDir, script));
                    try
                    {
                        await conn.ExecuteAsync(sql);
                    }
                    catch (NpgsqlException ex)
                    {
                        // Every test fails if setup fails, so say which script broke
                        // rather than leave a bare Postgres error on each one.
                        throw new InvalidOperationException($"Loading DatabaseSetup/migrations/{script} failed: {ex.Message}", ex);
                    }
                }

                // The same grants as DatabaseSetup/03-app-user.sql
                await conn.ExecuteAsync($"GRANT USAGE ON SCHEMA public TO {AppRole}");
                await conn.ExecuteAsync($"GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {AppRole}");
                await conn.ExecuteAsync($"GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO {AppRole}");
            }
        }

        private async Task DropDatabaseAsync()
        {
            NpgsqlConnection.ClearAllPools();
            await using var conn = new NpgsqlConnection(AdminConnectionString("postgres"));
            await conn.OpenAsync();
            await conn.ExecuteAsync($"DROP DATABASE IF EXISTS {DatabaseName} WITH (FORCE)");
            await conn.ExecuteAsync($"DROP ROLE IF EXISTS {AppRole}");
        }

        private static string FindRepoRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "VontaGenta.sln")))
                    return dir.FullName;
            }
            throw new InvalidOperationException($"Can't find VontaGenta.sln above {AppContext.BaseDirectory}.");
        }
    }
}

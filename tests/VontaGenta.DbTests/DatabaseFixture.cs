using System.Security.Cryptography;
using DbUp.Engine.Output;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using VontaGenta.Data;
using VontaGenta.Migrations;

[assembly: AssemblyFixture(typeof(VontaGenta.DbTests.DatabaseFixture))]

namespace VontaGenta.DbTests
{
    /// <summary>
    /// A throwaway database shared by every test in the run.
    ///
    /// The server and superuser come from the standard libpq variables (PGHOST,
    /// PGPORT, PGUSER, PGPASSWORD), as in the acceptance tests. The fixture
    /// creates a database, a role that owns it and a role for the app, and runs the
    /// migrations as the owner. The app role has the same grants as in
    /// DatabaseSetup/02-app-user.sql. It doesn't own the tables, and neither role is
    /// a superuser, so permissions and row level security work as they do in
    /// production. Everything is dropped at the end of the run.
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
        private readonly string _ownerPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        private readonly string _ownerRole;

        public string DatabaseName { get; }
        public string AppRole { get; }
        public bool IsConfigured => _adminConnectionString != null;

        public TestData Data { get; private set; } = null!;

        public DatabaseFixture()
        {
            var suffix = $"{DateTime.Now:yyyyMMdd_HHmmss}_{Convert.ToHexString(RandomNumberGenerator.GetBytes(3)).ToLowerInvariant()}";
            DatabaseName = NamePrefix + suffix;
            AppRole = NamePrefix + "app_" + suffix;
            _ownerRole = NamePrefix + "owner_" + suffix;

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

        /// <summary>The app's own source of connections, as the app role. Shared by every test that needs it.</summary>
        public NpgsqlDataSource AppDataSource => field ??= DatabaseConnection.CreateDataSource(AppConnectionString);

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
            return new UnitOfWork(AppDataSource, NullLoggerFactory.Instance, new UpperInvariantLookupNormalizer());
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
            if (!IsConfigured)
                return;

            await AppDataSource.DisposeAsync();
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
                await conn.ExecuteAsync($"CREATE ROLE {_ownerRole} LOGIN PASSWORD '{_ownerPassword}'");
                await conn.ExecuteAsync($"CREATE ROLE {AppRole} LOGIN PASSWORD '{_appPassword}'");
                await conn.ExecuteAsync($"GRANT ALL PRIVILEGES ON DATABASE {DatabaseName} TO {_ownerRole}");
                await conn.ExecuteAsync($"GRANT CONNECT ON DATABASE {DatabaseName} TO {AppRole}");
            }

            await using (var conn = new NpgsqlConnection(AdminConnectionString(DatabaseName)))
            {
                await conn.OpenAsync();
                await conn.ExecuteAsync($"GRANT ALL ON SCHEMA public TO {_ownerRole}");

                // The same as DatabaseSetup/02-app-user.sql. The app role gets access
                // to the tables as the migrations create them.
                await conn.ExecuteAsync($"GRANT USAGE ON SCHEMA public TO {AppRole}");
                await conn.ExecuteAsync($"ALTER DEFAULT PRIVILEGES FOR ROLE {_ownerRole} IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO {AppRole}");
                await conn.ExecuteAsync($"ALTER DEFAULT PRIVILEGES FOR ROLE {_ownerRole} IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO {AppRole}");

                var ownerConnectionString = new NpgsqlConnectionStringBuilder(AdminConnectionString(DatabaseName))
                {
                    Username = _ownerRole,
                    Password = _ownerPassword,
                }.ConnectionString;
                var result = Migrator.Run(ownerConnectionString, new NoOpUpgradeLog());
                if (!result.Successful)
                {
                    // Every test fails if setup fails, so say which script broke
                    // rather than leave a bare Postgres error on each one.
                    throw new InvalidOperationException(
                        $"Migration {result.ErrorScript?.Name} failed: {result.Error.Message}", result.Error);
                }
            }
        }

        private async Task DropDatabaseAsync()
        {
            NpgsqlConnection.ClearAllPools();
            await using var conn = new NpgsqlConnection(AdminConnectionString("postgres"));
            await conn.OpenAsync();
            await conn.ExecuteAsync($"DROP DATABASE IF EXISTS {DatabaseName} WITH (FORCE)");
            await conn.ExecuteAsync($"DROP ROLE IF EXISTS {AppRole}");
            await conn.ExecuteAsync($"DROP ROLE IF EXISTS {_ownerRole}");
        }
    }
}

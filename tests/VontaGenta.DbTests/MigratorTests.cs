using System.Reflection;
using System.Security.Cryptography;
using DbUp.Engine;
using DbUp.Engine.Output;
using DbUp.ScriptProviders;
using VontaGenta.Migrations;

namespace VontaGenta.DbTests
{
    /// <summary>
    /// Checks the migration runner against an empty database of its own for each
    /// test, connected as an owner role that isn't a superuser, as in production.
    /// </summary>
    public sealed class MigratorTests(DatabaseFixture db) : IAsyncLifetime
    {
        private readonly string _database = $"vonta_dbtest_migrator_{Suffix()}";
        private readonly string _owner = $"vonta_dbtest_owner_{Suffix()}";
        private readonly string _password = Suffix();
        private string _connectionString = "";

        [Fact]
        public async Task RunsEveryScriptOnceInOrder()
        {
            var first = Migrator.Run(_connectionString, new NoOpUpgradeLog());
            Assert.True(first.Successful, first.Error?.ToString());
            Assert.Equal(ScriptNames(), first.Scripts.Select(s => s.Name));

            var second = Migrator.Run(_connectionString, new NoOpUpgradeLog());
            Assert.True(second.Successful, second.Error?.ToString());
            Assert.Empty(second.Scripts);

            await using var conn = await OpenAsync(_connectionString);
            Assert.True(await conn.ExecuteScalarAsync<long>("SELECT count(*) FROM currencies") > 0);
        }

        [Fact]
        public async Task AppRoleCantUseTheJournal()
        {
            await using var conn = await OpenAsync(_connectionString);
            // As in DatabaseSetup/02-app-user.sql, limited to the public schema
            await conn.ExecuteAsync($"GRANT USAGE ON SCHEMA public TO {db.AppRole}");
            await conn.ExecuteAsync($"ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO {db.AppRole}");

            Assert.True(Migrator.Run(_connectionString, new NoOpUpgradeLog()).Successful);

            Assert.True(await conn.ExecuteScalarAsync<bool>(
                "SELECT has_table_privilege(@Role, 'public.clients', 'SELECT')", new { Role = db.AppRole }));
            var hasAccess = await conn.ExecuteScalarAsync<bool>(
                "SELECT has_schema_privilege(@Role, @Schema, 'USAGE, CREATE')",
                new { Role = db.AppRole, Schema = Migrator.JournalSchema });
            Assert.False(hasAccess);
        }

        [Fact]
        public async Task FailedScriptIsRolledBackAndStopsTheRun()
        {
            var result = Migrator.Run(_connectionString, new NoOpUpgradeLog(), new StaticScriptProvider(
            [
                new SqlScript("0001_works.sql", "CREATE TABLE one (id int);"),
                new SqlScript("0002_fails.sql", "CREATE TABLE two (id int); SELECT 1 / 0;"),
                new SqlScript("0003_not_reached.sql", "CREATE TABLE three (id int);"),
            ]));

            Assert.False(result.Successful);
            Assert.Equal("0002_fails.sql", result.ErrorScript.Name);

            await using var conn = await OpenAsync(_connectionString);
            Assert.Equal(["one"], await conn.QueryAsync<string>(
                "SELECT tablename::text FROM pg_tables WHERE schemaname = 'public'"));
            Assert.Equal(["0001_works.sql"], await conn.QueryAsync<string>(
                $"SELECT scriptname::text FROM {Migrator.JournalSchema}.{Migrator.JournalTable}"));
        }

        [Fact]
        public void ScriptsCanUseDollarQuoting()
        {
            var result = Migrator.Run(_connectionString, new NoOpUpgradeLog(), new StaticScriptProvider(
                [new SqlScript("0001_block.sql", "DO $body$ BEGIN PERFORM 1; END $body$;")]));

            Assert.True(result.Successful, result.Error?.ToString());
        }

        [Fact]
        public void ScriptsAreNumberedWithoutGapsOrDuplicates()
        {
            var names = ScriptNames();

            Assert.NotEmpty(names);
            Assert.All(names, name => Assert.Matches("^[0-9]{4}_[a-z0-9_]+\\.sql$", name));
            Assert.Equal(Enumerable.Range(1, names.Count),
                names.Select(name => int.Parse(name[..4], System.Globalization.CultureInfo.InvariantCulture)));
        }

        public async ValueTask InitializeAsync()
        {
            // The tests are skipped here if no server is configured
            await using var conn = await db.OpenAdminConnectionAsync();
            _connectionString = new NpgsqlConnectionStringBuilder(db.AppConnectionString)
            {
                Database = _database,
                Username = _owner,
                Password = _password,
                Pooling = false,
            }.ConnectionString;

            // The same rights as DatabaseSetup/01-init-db.sql gives the owner
            await conn.ExecuteAsync($"CREATE ROLE {_owner} LOGIN PASSWORD '{_password}'");
            await conn.ExecuteAsync($"CREATE DATABASE {_database} WITH ENCODING 'UTF8'");
            await conn.ExecuteAsync($"GRANT ALL PRIVILEGES ON DATABASE {_database} TO {_owner}");

            await using var admin = await OpenAsync(new NpgsqlConnectionStringBuilder(conn.ConnectionString)
            {
                Database = _database,
                Password = Environment.GetEnvironmentVariable("PGPASSWORD"),
            }.ConnectionString);
            await admin.ExecuteAsync($"GRANT ALL ON SCHEMA public TO {_owner}");
        }

        public async ValueTask DisposeAsync()
        {
            if (!db.IsConfigured)
                return;

            await using var conn = await db.OpenAdminConnectionAsync();
            await conn.ExecuteAsync($"DROP DATABASE IF EXISTS {_database} WITH (FORCE)");
            await conn.ExecuteAsync($"DROP ROLE IF EXISTS {_owner}");
        }

        private static List<string> ScriptNames() =>
            [.. typeof(Migrator).Assembly.GetManifestResourceNames().Where(Migrator.IsScript).Order(StringComparer.Ordinal)];

        private static async Task<NpgsqlConnection> OpenAsync(string connectionString)
        {
            var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync(TestContext.Current.CancellationToken);
            return conn;
        }

        private static string Suffix() => Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
    }
}

using System.Security.Cryptography;
using DbUp.Engine.Output;
using VontaGenta.Migrations;

namespace VontaGenta.DbTests
{
    /// <summary>
    /// Sets up a database the way the migrations job does on a new Azure server. The
    /// administrator can create databases and roles but isn't a superuser, as in Azure.
    /// Only Azure has the function that links a role to an identity, so these tests
    /// create the app's role with a password instead.
    /// </summary>
    public sealed class FirstTimeSetupTests(DatabaseFixture db) : IAsyncLifetime
    {
        private readonly string _database = $"vonta_dbtest_setup_{Suffix()}";
        private readonly string _administrator = $"vonta_dbtest_admin_{Suffix()}";
        private readonly string _appRole = $"vonta_dbtest_app_{Suffix()}";
        private readonly string _password = Suffix();
        private int _rolesCreated;

        [Fact]
        public async Task AppCanUseTheTablesButDoesNotOwnThem()
        {
            SetUpAndMigrate();

            await using var conn = new NpgsqlConnection(ConnectionString(_appRole));
            await conn.OpenAsync(TestContext.Current.CancellationToken);

            Assert.True(await conn.ExecuteScalarAsync<long>("SELECT count(*) FROM currencies") > 0);
            // Row level security doesn't apply to a table's owner, or to roles that bypass it
            Assert.Equal(0, await conn.ExecuteScalarAsync<long>(
                "SELECT count(*) FROM pg_tables WHERE schemaname = 'public' AND tableowner = current_user"));
            Assert.False(await conn.ExecuteScalarAsync<bool>(
                "SELECT rolsuper OR rolbypassrls OR rolcreaterole OR rolcreatedb FROM pg_roles WHERE rolname = current_user"));
            Assert.False(await conn.ExecuteScalarAsync<bool>(
                "SELECT pg_has_role(current_user, @Administrator, 'MEMBER')", new { Administrator = _administrator }));
            Assert.False(await conn.ExecuteScalarAsync<bool>(
                "SELECT has_schema_privilege('public', 'CREATE')"));
        }

        [Fact]
        public void CanRunAgain()
        {
            SetUpAndMigrate();
            SetUpAndMigrate();

            Assert.Equal(1, _rolesCreated);
        }

        public async ValueTask InitializeAsync()
        {
            // The tests are skipped here if no server is configured
            await using var conn = await db.OpenAdminConnectionAsync();
            await conn.ExecuteAsync($"CREATE ROLE {_administrator} LOGIN CREATEDB CREATEROLE PASSWORD '{_password}'");
        }

        public async ValueTask DisposeAsync()
        {
            if (!db.IsConfigured)
                return;

            await using var conn = await db.OpenAdminConnectionAsync();
            await conn.ExecuteAsync($"DROP DATABASE IF EXISTS {_database} WITH (FORCE)");
            await conn.ExecuteAsync($"DROP ROLE IF EXISTS {_appRole}");
            await conn.ExecuteAsync($"DROP ROLE IF EXISTS {_administrator}");
        }

        private void SetUpAndMigrate()
        {
            FirstTimeSetup.Run(ConnectionString(_administrator), _appRole, connection =>
            {
                connection.Execute($"CREATE ROLE {_appRole} LOGIN PASSWORD '{_password}'");
                _rolesCreated++;
            });

            var result = Migrator.Run(ConnectionString(_administrator), new NoOpUpgradeLog());
            Assert.True(result.Successful, result.Error?.ToString());
        }

        private string ConnectionString(string user) => new NpgsqlConnectionStringBuilder(db.AppConnectionString)
        {
            Database = _database,
            Username = user,
            Password = _password,
            Pooling = false,
        }.ConnectionString;

        private static string Suffix() => Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
    }
}

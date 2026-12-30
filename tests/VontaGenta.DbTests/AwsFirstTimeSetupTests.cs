using System.Security.Cryptography;
using DbUp.Engine.Output;
using VontaGenta.Migrations;
using VontaGenta.Migrations.Aws;

namespace VontaGenta.DbTests
{
    /// <summary>
    /// Sets up a database the way the migrations do on a new RDS server. The master user can
    /// create databases and roles but isn't a superuser, as in RDS. A role made for the test
    /// takes the place of RDS's own rds_iam.
    /// </summary>
    public sealed class AwsFirstTimeSetupTests(DatabaseFixture db) : IAsyncLifetime
    {
        private readonly string _database = $"vonta_dbtest_setup_{Suffix()}";
        private readonly string _master = $"vonta_dbtest_master_{Suffix()}";
        private readonly string _appRole = $"vonta_dbtest_app_{Suffix()}";
        private readonly string _iamRole = $"vonta_dbtest_iam_{Suffix()}";
        private readonly string _password = Suffix();

        [Fact]
        public async Task AppCanUseTheTablesButDoesNotOwnThem()
        {
            SetUpAndMigrate();

            // RDS would take a token
            await using (var admin = await db.OpenAdminConnectionAsync())
                await admin.ExecuteAsync($"ALTER ROLE {_appRole} PASSWORD '{_password}'");

            await using var conn = new NpgsqlConnection(ConnectionString(_appRole));
            await conn.OpenAsync(TestContext.Current.CancellationToken);

            Assert.True(await conn.ExecuteScalarAsync<long>("SELECT count(*) FROM currencies") > 0);
            // Row level security doesn't apply to a table's owner, or to roles that bypass it
            Assert.Equal(0, await conn.ExecuteScalarAsync<long>(
                "SELECT count(*) FROM pg_tables WHERE schemaname = 'public' AND tableowner = current_user"));
            Assert.False(await conn.ExecuteScalarAsync<bool>(
                "SELECT rolsuper OR rolbypassrls OR rolcreaterole OR rolcreatedb FROM pg_roles WHERE rolname = current_user"));
            Assert.False(await conn.ExecuteScalarAsync<bool>(
                "SELECT pg_has_role(current_user, @Master, 'MEMBER')", new { Master = _master }));
            Assert.False(await conn.ExecuteScalarAsync<bool>(
                "SELECT has_schema_privilege('public', 'CREATE')"));
        }

        [Fact]
        public async Task AppRoleCanOnlySignInWithAToken()
        {
            SetUpAndMigrate();

            await using var conn = await db.OpenAdminConnectionAsync();
            Assert.True(await conn.ExecuteScalarAsync<bool>(
                "SELECT rolcanlogin AND rolpassword IS NULL FROM pg_authid WHERE rolname = @AppRole", new { AppRole = _appRole }));
            Assert.True(await conn.ExecuteScalarAsync<bool>(
                "SELECT pg_has_role(@AppRole, @IamRole, 'USAGE')", new { AppRole = _appRole, IamRole = _iamRole }));
        }

        [Fact]
        public void CanRunAgain()
        {
            SetUpAndMigrate();
            SetUpAndMigrate();
        }

        public async ValueTask InitializeAsync()
        {
            // The tests are skipped here if no server is configured
            await using var conn = await db.OpenAdminConnectionAsync();
            await conn.ExecuteAsync($"CREATE ROLE {_master} LOGIN CREATEDB CREATEROLE PASSWORD '{_password}'");
            await conn.ExecuteAsync($"CREATE ROLE {_iamRole} ADMIN {_master}");
        }

        public async ValueTask DisposeAsync()
        {
            if (!db.IsConfigured)
                return;

            await using var conn = await db.OpenAdminConnectionAsync();
            await conn.ExecuteAsync($"DROP DATABASE IF EXISTS {_database} WITH (FORCE)");
            await conn.ExecuteAsync($"DROP ROLE IF EXISTS {_appRole}");
            await conn.ExecuteAsync($"DROP ROLE IF EXISTS {_iamRole}");
            await conn.ExecuteAsync($"DROP ROLE IF EXISTS {_master}");
        }

        private void SetUpAndMigrate()
        {
            AwsFirstTimeSetup.Run(ConnectionString(_master), _appRole, _iamRole);

            var result = Migrator.Run(ConnectionString(_master), new NoOpUpgradeLog());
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

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Amazon;
using Amazon.Runtime;
using VontaGenta.Data;
using VontaGenta.Migrations;

namespace VontaGenta.DbTests
{
    /// <summary>
    /// Checks the sign-in used in AWS. Only RDS can check a token, so these look at what is sent, and use
    /// a role made for the test in place of RDS's own rds_iam, which turns a role's password off.
    /// </summary>
    public sealed class RdsSignInTests(DatabaseFixture db) : IAsyncLifetime
    {
        private readonly BasicAWSCredentials _credentials = new("test-key-id", "test-key");
        private readonly string _master = $"vonta_dbtest_master_{Suffix()}";
        private readonly string _iamRole = $"vonta_dbtest_iam_{Suffix()}";
        private readonly string _password = Suffix();

        [Fact]
        public async Task AppSendsATokenForItsServerAndRoleAsThePassword()
        {
            using var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            var port = ((IPEndPoint)server.LocalEndpoint).Port;
            await using var dataSource = DatabaseConnection.CreateRdsDataSource(
                $"Host=127.0.0.1;Port={port};Username=app;Database=vonta;SSL Mode=Disable;GSS Encryption Mode=Disable", _credentials, RegionEndpoint.EUWest2);

            var password = ReceivePassword(server, TestContext.Current.CancellationToken);
            await Assert.ThrowsAnyAsync<NpgsqlException>(async () =>
                await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken));

            AssertIsToken(await password, $"127.0.0.1:{port}/", "app");
        }

        [Fact]
        public void MigrationsUseATokenForTheirServerAndRole()
        {
            var connectionString = RdsSignIn.AddToken(
                "Host=db.example.com;Username=master;Database=vonta", _credentials, RegionEndpoint.EUWest2);

            AssertIsToken(new NpgsqlConnectionStringBuilder(connectionString).Password!, "db.example.com:5432/", "master");
        }

        [Fact]
        public async Task NewServersMasterPasswordIsTurnedOff()
        {
            RdsSignIn.TurnOffPassword(ConnectionString("token that isn't accepted yet"), _password, _iamRole);

            Assert.True(await MasterMustUseTokenAsync());
        }

        [Fact]
        public async Task MasterPasswordIsNotUsedOnceTheTokenWorks()
        {
            // The server accepts this, as RDS accepts a token after the first time
            RdsSignIn.TurnOffPassword(ConnectionString(_password), "not the password", _iamRole);

            Assert.False(await MasterMustUseTokenAsync());
        }

        [Fact]
        public void RefusedTokenIsAnErrorWithoutTheMasterPassword()
        {
            var ex = Assert.Throws<PostgresException>(() =>
                RdsSignIn.TurnOffPassword(ConnectionString("wrong"), masterPassword: null, _iamRole));

            Assert.Equal(PostgresErrorCodes.InvalidPassword, ex.SqlState);
        }

        public async ValueTask InitializeAsync()
        {
            // The tests are skipped here if no server is configured
            await using var conn = await db.OpenAdminConnectionAsync();
            // Like the RDS master user, it isn't a superuser but can grant the role
            await conn.ExecuteAsync($"CREATE ROLE {_master} LOGIN CREATEDB CREATEROLE PASSWORD '{_password}'");
            await conn.ExecuteAsync($"CREATE ROLE {_iamRole} ADMIN {_master}");
            await conn.ExecuteAsync($"GRANT {_iamRole} TO {_master} WITH INHERIT FALSE, SET FALSE");
        }

        public async ValueTask DisposeAsync()
        {
            if (!db.IsConfigured)
                return;

            await using var conn = await db.OpenAdminConnectionAsync();
            await conn.ExecuteAsync($"DROP OWNED BY {_master}; DROP ROLE {_iamRole}; DROP ROLE {_master}");
        }

        private static void AssertIsToken(string password, string server, string user)
        {
            Assert.StartsWith(server, password, StringComparison.Ordinal);
            Assert.Contains("Action=connect", password, StringComparison.Ordinal);
            Assert.Contains($"DBUser={user}", password, StringComparison.Ordinal);
            Assert.Contains("eu-west-2%2Frds-db%2Faws4_request", password, StringComparison.Ordinal);
            Assert.Contains("X-Amz-Expires=900", password, StringComparison.Ordinal);
            Assert.Contains("X-Amz-Signature=", password, StringComparison.Ordinal);
        }

        /// <summary>Asks one client for its password, as a PostgreSQL server does, and then hangs up.</summary>
        private static async Task<string> ReceivePassword(TcpListener server, CancellationToken ct)
        {
            using var client = await server.AcceptTcpClientAsync(ct);
            await using var stream = client.GetStream();

            // Each message has its length first. All but the start-up message have a type before that.
            var length = new byte[4];
            await stream.ReadExactlyAsync(length, ct);
            await stream.ReadExactlyAsync(new byte[BinaryPrimitives.ReadInt32BigEndian(length) - 4], ct);

            // "R" with the number 3 asks for the password itself, which is how RDS takes a token
            await stream.WriteAsync(new byte[] { (byte)'R', 0, 0, 0, 8, 0, 0, 0, 3 }, ct);

            await stream.ReadExactlyAsync(new byte[1], ct);
            await stream.ReadExactlyAsync(length, ct);
            var password = new byte[BinaryPrimitives.ReadInt32BigEndian(length) - 4];
            await stream.ReadExactlyAsync(password, ct);
            return Encoding.UTF8.GetString(password).TrimEnd('\0');
        }

        private async Task<bool> MasterMustUseTokenAsync()
        {
            await using var conn = await db.OpenAdminConnectionAsync();
            return await conn.ExecuteScalarAsync<bool>(
                "SELECT pg_has_role(@Master, @IamRole, 'USAGE')", new { Master = _master, IamRole = _iamRole });
        }

        private string ConnectionString(string password) => new NpgsqlConnectionStringBuilder(db.AppConnectionString)
        {
            Username = _master,
            Password = password,
        }.ConnectionString;

        private static string Suffix() => Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
    }
}

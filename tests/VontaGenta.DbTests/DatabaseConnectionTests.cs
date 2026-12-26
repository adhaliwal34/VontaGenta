using Azure.Core;
using VontaGenta.Data;

namespace VontaGenta.DbTests
{
    /// <summary>
    /// Checks the sign-in used in Azure, with a stand-in for the managed identity. PostgreSQL gets the
    /// token as the password, so a "token" that is the app role's password must be accepted here.
    /// </summary>
    public class DatabaseConnectionTests(DatabaseFixture db)
    {
        [Fact]
        public async Task CredentialsTokenIsSentAsThePassword()
        {
            db.SkipIfNotConfigured();
            var withPassword = new NpgsqlConnectionStringBuilder(db.AppConnectionString);
            var credential = new FakeCredential(withPassword.Password!);

            await using var dataSource = DatabaseConnection.CreateDataSource(WithoutPassword(withPassword), credential);
            await using var conn = await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);

            Assert.Equal(db.AppRole, await conn.ExecuteScalarAsync<string>("SELECT current_user"));
            Assert.Equal(["https://ossrdbms-aad.database.windows.net/.default"], credential.RequestedScopes);
        }

        [Fact]
        public async Task WrongTokenIsRefused()
        {
            db.SkipIfNotConfigured();
            var connectionString = WithoutPassword(new NpgsqlConnectionStringBuilder(db.AppConnectionString));

            await using var dataSource = DatabaseConnection.CreateDataSource(connectionString, new FakeCredential("wrong"));

            var ex = await Assert.ThrowsAsync<PostgresException>(async () =>
                await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken));
            Assert.Equal(PostgresErrorCodes.InvalidPassword, ex.SqlState);
        }

        private static string WithoutPassword(NpgsqlConnectionStringBuilder builder) =>
            new NpgsqlConnectionStringBuilder(builder.ConnectionString) { Password = null }.ConnectionString;

        private sealed class FakeCredential(string token) : TokenCredential
        {
            public string[] RequestedScopes { get; private set; } = [];

            public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
            {
                RequestedScopes = requestContext.Scopes;
                return new AccessToken(token, DateTimeOffset.UtcNow.AddHours(1));
            }

            public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
                ValueTask.FromResult(GetToken(requestContext, cancellationToken));
        }
    }
}

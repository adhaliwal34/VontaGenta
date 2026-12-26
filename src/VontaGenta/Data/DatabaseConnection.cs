using Azure.Core;
using Npgsql;

namespace VontaGenta.Data
{
    public static class DatabaseConnection
    {
        /// <summary>What a token must be for, so that Azure Database for PostgreSQL accepts it.</summary>
        private static readonly string[] TokenScopes = ["https://ossrdbms-aad.database.windows.net/.default"];

        /// <summary>
        /// Creates the source of every database connection. With a <paramref name="credential"/>, each new
        /// connection signs in with an Entra ID token in place of a password, so the connection string mustn't
        /// have one. The credential caches its token and renews it before it expires.
        /// </summary>
        public static NpgsqlDataSource CreateDataSource(string connectionString, TokenCredential? credential = null)
        {
            var builder = new NpgsqlDataSourceBuilder(connectionString);

            if (credential != null)
            {
                builder.UsePasswordProvider(
                    _ => credential.GetToken(new TokenRequestContext(TokenScopes), CancellationToken.None).Token,
                    async (_, ct) => (await credential.GetTokenAsync(new TokenRequestContext(TokenScopes), ct)).Token);
            }

            return builder.Build();
        }
    }
}

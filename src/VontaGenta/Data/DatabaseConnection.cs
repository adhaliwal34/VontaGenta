using Amazon;
using Amazon.RDS.Util;
using Amazon.Runtime;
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

        /// <summary>
        /// Creates the source of every database connection in AWS, where RDS takes a token signed with
        /// <paramref name="credentials"/> in place of a password. A token is only accepted for 15 minutes,
        /// so each new connection makes its own. That needs no request, unless the credentials have expired.
        /// </summary>
        public static NpgsqlDataSource CreateRdsDataSource(string connectionString, AWSCredentials credentials, RegionEndpoint region)
        {
            var builder = new NpgsqlDataSourceBuilder(connectionString);

            // The token is only valid for this server and role
            var host = builder.ConnectionStringBuilder.Host;
            var port = builder.ConnectionStringBuilder.Port;
            var user = builder.ConnectionStringBuilder.Username;

            builder.UsePasswordProvider(
                _ => RDSAuthTokenGenerator.GenerateAuthToken(credentials, region, host, port, user),
                async (_, _) => await RDSAuthTokenGenerator.GenerateAuthTokenAsync(credentials, region, host, port, user));

            return builder.Build();
        }
    }
}

using Amazon;
using Amazon.RDS.Util;
using Amazon.Runtime;
using Npgsql;

namespace VontaGenta.Data
{
    public static class RdsConnection
    {
        /// <summary>
        /// Creates the source of every database connection in AWS, where RDS takes a token signed with
        /// <paramref name="credentials"/> in place of a password. A token is only accepted for 15 minutes,
        /// so each new connection makes its own. That needs no request, unless the credentials have expired.
        /// </summary>
        public static NpgsqlDataSource CreateDataSource(string connectionString, AWSCredentials credentials, RegionEndpoint region)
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

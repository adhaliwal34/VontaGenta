using Amazon;
using Amazon.RDS.Util;
using Amazon.Runtime;
using Npgsql;

namespace VontaGenta.Migrations.Aws
{
    /// <summary>
    /// Signs in to Amazon RDS with an IAM token in place of a password. In Azure the server is
    /// created without passwords, but RDS always gives its master user one, so on a new server
    /// this has to turn it off.
    /// </summary>
    public static class RdsSignIn
    {
        /// <summary>Every RDS server has this role. Its members can only sign in with a token.</summary>
        internal const string IamRole = "rds_iam";

        /// <summary>
        /// The token is accepted for 15 minutes, which is longer than AWS lets the migrations run.
        /// </summary>
        public static string AddToken(string connectionString, AWSCredentials credentials, RegionEndpoint region)
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString);
            builder.Password = RDSAuthTokenGenerator.GenerateAuthToken(credentials, region, builder.Host, builder.Port, builder.Username);
            return builder.ConnectionString;
        }

        /// <summary>
        /// Makes sure that the master user can only sign in with a token. <paramref name="connectionString"/>
        /// has the token. A new server doesn't accept it, so this signs in with <paramref name="masterPassword"/>
        /// that one time. From then on the server refuses the password, including any that AWS changes it to.
        /// </summary>
        public static void TurnOffPassword(string connectionString, string? masterPassword) =>
            TurnOffPassword(connectionString, masterPassword, IamRole);

        internal static void TurnOffPassword(string connectionString, string? masterPassword, string iamRole)
        {
            // The app's database may not exist yet
            var withToken = new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres", Pooling = false };
            try
            {
                using var connection = new NpgsqlConnection(withToken.ConnectionString);
                connection.Open();
                return;
            }
            catch (PostgresException ex) when (!string.IsNullOrEmpty(masterPassword) &&
                ex.SqlState is PostgresErrorCodes.InvalidPassword or PostgresErrorCodes.InvalidAuthorizationSpecification)
            {
                Console.WriteLine("The server doesn't accept the token. That's expected if it's new.");
            }

            var withPassword = new NpgsqlConnectionStringBuilder(withToken.ConnectionString) { Password = masterPassword };
            using var master = new NpgsqlConnection(withPassword.ConnectionString);
            master.Open();

            using var builder = new NpgsqlCommandBuilder();
            using var command = new NpgsqlCommand($"GRANT {builder.QuoteIdentifier(iamRole)} TO CURRENT_USER", master);
            command.ExecuteNonQuery();
            Console.WriteLine("Turned off the master user's password.");
        }
    }
}

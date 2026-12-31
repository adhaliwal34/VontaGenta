using Npgsql;

namespace VontaGenta.Migrations.Aws
{
    /// <summary>
    /// Creates the database and the app's role on a new RDS server. Only the way the role
    /// signs in is different from Azure, so FirstTimeSetup does the rest.
    /// </summary>
    public static class AwsFirstTimeSetup
    {
        /// <summary>The web app's limited role, as in FirstTimeSetup.</summary>
        private const string AppRole = "vonta_genta_app_user";

        /// <summary>
        /// Connect as the RDS master user, which then owns the database and everything the migrations
        /// create in it. The app's role gets no password. It can only sign in with a token, which RDS
        /// accepts from an IAM role that's allowed to connect as it.
        /// </summary>
        public static void Run(string connectionString) => Run(connectionString, AppRole, RdsSignIn.IamRole);

        internal static void Run(string connectionString, string appRole, string iamRole) =>
            FirstTimeSetup.Run(connectionString, appRole, connection =>
            {
                using var builder = new NpgsqlCommandBuilder();
                var role = builder.QuoteIdentifier(appRole);
                using var command = new NpgsqlCommand(
                    $"CREATE ROLE {role} LOGIN; GRANT {builder.QuoteIdentifier(iamRole)} TO {role}", connection);
                command.ExecuteNonQuery();
            });
    }
}

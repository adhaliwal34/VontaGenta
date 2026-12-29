using System.Globalization;
using Npgsql;

namespace VontaGenta.Migrations
{
    /// <summary>
    /// Creates the database and the app's role on a new Azure or AWS server. Only the
    /// containers can reach that server, so nobody can run the scripts in
    /// DatabaseSetup there. The role gets the same rights as in 02-app-user.sql.
    ///
    /// It can run every time, because it only creates what's missing.
    /// </summary>
    public static class FirstTimeSetup
    {
        /// <summary>
        /// The web app's limited role, as in development. It never owns anything. The owner is
        /// the role this connects as: the migrations identity in Azure and the master user in AWS,
        /// which do the job of vonta_genta_db_user in development.
        /// </summary>
        private const string AppRole = "vonta_genta_app_user";

        /// <summary>
        /// Connect as the server's Entra administrator, which then owns the database and
        /// everything the migrations create in it. <paramref name="appObjectId"/> is the
        /// object ID of the managed identity that will sign in as the app's role.
        /// </summary>
        public static void Run(string connectionString, Guid appObjectId) =>
            Run(connectionString, AppRole, connection =>
            {
                // Azure's function for a role that signs in with an Entra ID token. The last two
                // arguments mean it isn't an administrator, and that MFA isn't required.
                using var command = new NpgsqlCommand(
                    "SELECT pg_catalog.pgaadauth_create_principal_with_oid(@role, @objectId, 'service', false, false)", connection);
                command.Parameters.AddWithValue("role", AppRole);
                command.Parameters.AddWithValue("objectId", appObjectId.ToString("D", CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
            });

        /// <summary>
        /// Connect as the RDS master user, which then owns the database and everything the migrations
        /// create in it. The app's role gets no password. It can only sign in with a token, which RDS
        /// accepts from an IAM role that's allowed to connect as it.
        /// </summary>
        public static void RunOnRds(string connectionString) =>
            Run(connectionString, AppRole, connection =>
                Execute(connection, $"CREATE ROLE {Quote(AppRole)} LOGIN; GRANT {Quote(RdsSignIn.IamRole)} TO {Quote(AppRole)}"));

        internal static void Run(string connectionString, string appRole, Action<NpgsqlConnection> createAppRole)
        {
            var database = new NpgsqlConnectionStringBuilder(connectionString).Database
                ?? throw new ArgumentException("The connection string needs a database.", nameof(connectionString));

            // The database may not exist yet, so this starts in the one every server has
            var serverConnectionString = new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres" }.ConnectionString;
            using (var server = Open(serverConnectionString))
            {
                if (!Exists(server, "SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", database))
                    Execute(server, $"CREATE DATABASE {Quote(database)} WITH ENCODING 'UTF8'");

                if (!Exists(server, "SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @name)", appRole))
                    createAppRole(server);

                Execute(server, $"GRANT CONNECT ON DATABASE {Quote(database)} TO {Quote(appRole)}");
            }

            // Before the migrations, so that it covers every table and sequence they create
            using var connection = Open(connectionString);
            Execute(connection, $"GRANT USAGE ON SCHEMA public TO {Quote(appRole)}");
            Execute(connection, $"ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO {Quote(appRole)}");
            Execute(connection, $"ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO {Quote(appRole)}");
        }

        private static NpgsqlConnection Open(string connectionString)
        {
            var connection = new NpgsqlConnection(connectionString);
            connection.Open();
            return connection;
        }

        private static bool Exists(NpgsqlConnection connection, string sql, string name)
        {
            using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddWithValue("name", name);
            return (bool)command.ExecuteScalar()!;
        }

        private static void Execute(NpgsqlConnection connection, string sql)
        {
            using var command = new NpgsqlCommand(sql, connection);
            command.ExecuteNonQuery();
        }

        private static string Quote(string identifier)
        {
            using var builder = new NpgsqlCommandBuilder();
            return builder.QuoteIdentifier(identifier);
        }
    }
}

using System.Reflection;
using DbUp;
using DbUp.Engine;
using DbUp.Engine.Output;
using DbUp.ScriptProviders;
using Npgsql;

namespace VontaGenta.Migrations
{
    /// <summary>
    /// Brings a database up to date by running the scripts in
    /// DatabaseSetup/migrations that it hasn't had yet, in order of their names.
    ///
    /// Connect as the role that owns the tables, not the app's role. Row level
    /// security doesn't apply to the owner, so scripts see the rows of every org.
    /// </summary>
    public static class Migrator
    {
        /// <summary>
        /// Holds the record of the scripts that have run. It's separate from public
        /// so that grants on the app's tables don't give the app role access to it.
        /// </summary>
        public const string JournalSchema = "migrations";
        public const string JournalTable = "appliedscripts";

        /// <summary>
        /// Runs the outstanding scripts, each in its own transaction, and stops at the
        /// first that fails. Check <see cref="DatabaseUpgradeResult.Successful"/>.
        /// </summary>
        public static DatabaseUpgradeResult Run(string connectionString, IUpgradeLog log) =>
            Run(connectionString, log, new EmbeddedScriptProvider(Assembly.GetExecutingAssembly(), IsScript));

        internal static DatabaseUpgradeResult Run(string connectionString, IUpgradeLog log, IScriptProvider scripts)
        {
            CreateJournalSchema(connectionString);

            return DeployChanges.To
                .PostgresqlDatabase(connectionString)
                .WithScripts(scripts)
                .WithTransactionPerScript()
                // Otherwise DbUp treats $name$ as one of its variables, which breaks dollar-quoted SQL
                .WithVariablesDisabled()
                .JournalToPostgresqlTable(JournalSchema, JournalTable)
                .LogTo(log)
                .Build()
                .PerformUpgrade();
        }

        internal static bool IsScript(string name) => name.EndsWith(".sql", StringComparison.Ordinal);

        /// <summary>DbUp creates its table but not the schema the table is in.</summary>
        private static void CreateJournalSchema(string connectionString)
        {
            using var connection = new NpgsqlConnection(connectionString);
            connection.Open();
            using var command = new NpgsqlCommand($"CREATE SCHEMA IF NOT EXISTS {JournalSchema}", connection);
            command.ExecuteNonQuery();
        }
    }
}

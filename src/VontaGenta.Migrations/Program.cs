using DbUp.Engine.Output;
using Npgsql;
using VontaGenta.Migrations;

// Only read from the environment, so the owner's password isn't in a file or on
// the command line, where other processes could see it.
const string ConnectionStringVariable = "VONTA_MIGRATIONS_CONNECTION_STRING";

var connectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable);
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine($"Set {ConnectionStringVariable} to a connection string for the role that owns the tables.");
    return 1;
}

try
{
    // DbUp logs the error if a script fails
    return Migrator.Run(connectionString, new ConsoleUpgradeLog()).Successful ? 0 : 1;
}
catch (Exception ex) when (ex is NpgsqlException or ArgumentException)
{
    Console.Error.WriteLine($"Can't connect to the database: {ex.Message}");
    return 1;
}

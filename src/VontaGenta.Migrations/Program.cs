using Azure.Core;
using Azure.Identity;
using DbUp.Engine.Output;
using Npgsql;
using VontaGenta.Migrations;

// Only read from the environment, so the owner's password isn't in a file or on
// the command line, where other processes could see it.
const string ConnectionStringVariable = "VONTA_MIGRATIONS_CONNECTION_STRING";

// Set in Azure only. The first is the client ID of the managed identity to sign in
// as, instead of a password in the connection string. The second is the object ID of
// the web app's identity, and turns on the first-time setup.
const string ClientIdVariable = "VONTA_MIGRATIONS_CLIENT_ID";
const string AppObjectIdVariable = "VONTA_MIGRATIONS_APP_OBJECT_ID";

var connectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable);
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine($"Set {ConnectionStringVariable} to a connection string for the role that owns the tables.");
    return 1;
}

try
{
    var clientId = Environment.GetEnvironmentVariable(ClientIdVariable);
    if (!string.IsNullOrWhiteSpace(clientId))
    {
        // PostgreSQL takes the token as the password. It lasts far longer than a run.
        var credential = new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId));
        var token = credential.GetToken(new TokenRequestContext(["https://ossrdbms-aad.database.windows.net/.default"]));
        connectionString = new NpgsqlConnectionStringBuilder(connectionString) { Password = token.Token }.ConnectionString;
    }

    var appObjectId = Environment.GetEnvironmentVariable(AppObjectIdVariable);
    if (!string.IsNullOrWhiteSpace(appObjectId))
    {
        FirstTimeSetup.Run(connectionString, Guid.Parse(appObjectId));
        Console.WriteLine("The database and the app's role are ready.");
    }

    // DbUp logs the error if a script fails
    return Migrator.Run(connectionString, new ConsoleUpgradeLog()).Successful ? 0 : 1;
}
catch (AuthenticationFailedException ex)
{
    Console.Error.WriteLine($"Can't sign in as the managed identity: {ex.Message}");
    return 1;
}
catch (Exception ex) when (ex is NpgsqlException or ArgumentException or FormatException)
{
    Console.Error.WriteLine($"Can't connect to the database or set it up: {ex.Message}");
    return 1;
}

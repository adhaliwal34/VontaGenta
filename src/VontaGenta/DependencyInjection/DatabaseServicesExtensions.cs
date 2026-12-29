using Amazon;
using Amazon.Runtime;
using Azure.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using VontaGenta.Data;

namespace VontaGenta.DependencyInjection
{
    public static class DatabaseServicesExtensions
    {
        /// <summary>
        /// Adds the one source of database connections, which Entity Framework and Dapper share.
        /// It signs in with the password in the connection string, unless one of these is set:
        /// - Database:ManagedIdentityClientId signs in to Azure Database for PostgreSQL as that managed identity.
        /// - Database:AwsRegion signs in to Amazon RDS, in that region, as the container's IAM role.
        /// </summary>
        public static IServiceCollection AddDatabaseServices(this IServiceCollection services)
        {
            services.AddSingleton(provider =>
            {
                var config = provider.GetRequiredService<IConfiguration>();
                var connectionString = config.GetConnectionString("ApplicationDbContext")
                    ?? throw new InvalidOperationException("Connection string not found");

                var clientId = config["Database:ManagedIdentityClientId"];
                var awsRegion = config["Database:AwsRegion"];
                if (!string.IsNullOrEmpty(awsRegion))
                {
                    if (!string.IsNullOrEmpty(clientId))
                        throw new InvalidOperationException("Set only one of Database:ManagedIdentityClientId and Database:AwsRegion");

                    // Only ever the container's role, never keys from a file or an environment variable
                    return DatabaseConnection.CreateRdsDataSource(
                        connectionString, new GenericContainerCredentials(), RegionEndpoint.GetBySystemName(awsRegion));
                }

                var credential = string.IsNullOrEmpty(clientId)
                    ? null
                    : new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId));

                return DatabaseConnection.CreateDataSource(connectionString, credential);
            });

            // ApplicationDbContext is added with Scoped lifetime by default.
            services.AddDbContext<ApplicationDbContext>((provider, options) =>
                options.UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>()));

            return services;
        }
    }
}

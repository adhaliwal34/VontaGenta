using Amazon;
using Amazon.Runtime;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using VontaGenta.Data;

namespace VontaGenta.DependencyInjection
{
    public static class AwsDatabaseServicesExtensions
    {
        /// <summary>
        /// Does the same as AddDatabaseServices, for AWS. It signs in to Amazon RDS as the container's
        /// IAM role. <paramref name="region"/> is the server's region, from Database:AwsRegion.
        /// </summary>
        public static IServiceCollection AddAwsDatabaseServices(this IServiceCollection services, string region)
        {
            services.AddSingleton(provider =>
            {
                var config = provider.GetRequiredService<IConfiguration>();
                var connectionString = config.GetConnectionString("ApplicationDbContext")
                    ?? throw new InvalidOperationException("Connection string not found");

                if (!string.IsNullOrEmpty(config["Database:ManagedIdentityClientId"]))
                    throw new InvalidOperationException("Set only one of Database:ManagedIdentityClientId and Database:AwsRegion");

                // Only ever the container's role, never keys from a file or an environment variable
                return RdsConnection.CreateDataSource(
                    connectionString, new GenericContainerCredentials(), RegionEndpoint.GetBySystemName(region));
            });

            // ApplicationDbContext is added with Scoped lifetime by default.
            services.AddDbContext<ApplicationDbContext>((provider, options) =>
                options.UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>()));

            return services;
        }
    }
}

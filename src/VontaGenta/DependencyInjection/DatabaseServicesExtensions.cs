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
        /// It signs in with the password in the connection string, unless Database:ManagedIdentityClientId
        /// is set. Then it signs in to Azure Database for PostgreSQL as that managed identity.
        /// </summary>
        public static IServiceCollection AddDatabaseServices(this IServiceCollection services)
        {
            services.AddSingleton(provider =>
            {
                var config = provider.GetRequiredService<IConfiguration>();
                var connectionString = config.GetConnectionString("ApplicationDbContext")
                    ?? throw new InvalidOperationException("Connection string not found");

                var clientId = config["Database:ManagedIdentityClientId"];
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

using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace VontaGenta.HealthChecks
{
    public static class HealthCheckExtensions
    {
        public static IServiceCollection AddAppHealthChecks(this IServiceCollection services)
        {
            services.AddHealthChecks()
                .AddCheck<DatabaseHealthCheck>("database", timeout: TimeSpan.FromSeconds(5));

            return services;
        }

        /// <summary>
        /// Adds two pages that need no login and show only "Healthy" or "Unhealthy". A failed live check means
        /// the app should be restarted. A failed ready check means it can't serve requests yet, for example
        /// because the database is down, which a restart wouldn't fix.
        /// </summary>
        public static void MapAppHealthChecks(this WebApplication app)
        {
            app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
            app.MapHealthChecks("/health/ready");
        }
    }
}

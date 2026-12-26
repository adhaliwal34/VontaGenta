using Microsoft.AspNetCore.DataProtection;
using VontaGenta.Data;

namespace VontaGenta.DependencyInjection
{
    public static class DataProtectionServicesExtensions
    {
        /// <summary>
        /// Keeps the keys that protect login cookies, form tokens and emailed links in the database.
        /// By default they're in files, which a container loses when it restarts, logging everyone out.
        /// They aren't encrypted, so anyone who can read the table could forge a login cookie.
        /// </summary>
        public static IServiceCollection AddDataProtectionServices(this IServiceCollection services)
        {
            services.AddDataProtection()
                // The default is the app's folder, which can differ between copies of the app
                .SetApplicationName("VontaGenta")
                .PersistKeysToDbContext<ApplicationDbContext>();

            return services;
        }
    }
}

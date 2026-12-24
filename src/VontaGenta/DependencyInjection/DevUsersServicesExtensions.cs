using VontaGenta.Services;

namespace VontaGenta.DependencyInjection
{
    public static class DevUsersServicesExtensions
    {
        public static IServiceCollection AddDevUsersServices(this IServiceCollection services)
        {
            services.AddTransient<IDevUsersService, DevUsersService>();
            return services;
        }
    }
}

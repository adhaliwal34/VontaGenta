using VontaGenta.Services;

namespace VontaGenta.DependencyInjection
{
    public static class ApplicationUsersServicesExtensions
    {
        public static IServiceCollection AddApplicationUsersServices(this IServiceCollection services)
        {
            services.AddTransient<IApplicationUsersService, ApplicationUsersService>();
            return services;
        }
    }
}

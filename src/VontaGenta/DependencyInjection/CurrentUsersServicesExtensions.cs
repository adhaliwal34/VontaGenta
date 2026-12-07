using VontaGenta.Services;

namespace VontaGenta.DependencyInjection
{
    public static class CurrentUsersServicesExtensions
    {
        public static IServiceCollection AddCurrentUsersServices(this IServiceCollection services)
        {
            services.AddHttpContextAccessor();
            services.AddScoped<ICurrentUser, CurrentUser>();
            return services;
        }
    }
}

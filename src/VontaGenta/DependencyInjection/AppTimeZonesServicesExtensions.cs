using VontaGenta.Services;

namespace VontaGenta.DependencyInjection
{
    public static class AppTimeZonesServicesExtensions
    {
        public static IServiceCollection AddAppTimeZonesServices(this IServiceCollection services)
        {
            services.AddSingleton<IAppTimeZonesHelper, AppTimeZonesHelper>();
            services.AddSingleton<IAppTimeZonesService, AppTimeZonesService>();
            services.AddTransient<ITimeZoneListService, TimeZoneListService>();
            return services;
        }
    }
}

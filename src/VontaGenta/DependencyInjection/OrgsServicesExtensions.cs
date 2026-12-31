using VontaGenta.Services;

namespace VontaGenta.DependencyInjection
{
    public static class OrgsServicesExtensions
    {
        public static IServiceCollection AddOrgsServices(this IServiceCollection services)
        {
            services.AddTransient<IOrgsService, OrgsService>();
            services.AddTransient<IUserOrgsService, UserOrgsService>();
            services.AddTransient<IOrgInvitesService, OrgInvitesService>();
            return services;
        }
    }
}

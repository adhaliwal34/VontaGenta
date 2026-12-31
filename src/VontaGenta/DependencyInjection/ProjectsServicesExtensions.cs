using VontaGenta.Services;

namespace VontaGenta.DependencyInjection
{
    public static class ProjectsServicesExtensions
    {
        public static IServiceCollection AddProjectsServices(this IServiceCollection services)
        {
            services.AddTransient<IProjectsService, ProjectsService>();
            return services;
        }
    }
}

using VontaGenta.Entities;

namespace VontaGenta.Mapping
{
    public static class ProjectsEntityMappings
    {
        // When editing a project keep the existing user. This should not be overwritten.
        public static void MapTo(this Project source, Project dest)
        {
            dest.Name = source.Name;
            dest.Description = source.Description;
            dest.StartDate = source.StartDate;
            dest.EndDate = source.EndDate;
            dest.ClientID = source.ClientID;
        }
    }
}

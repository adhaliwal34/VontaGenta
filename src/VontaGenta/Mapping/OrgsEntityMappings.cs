using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Mapping
{
    public static class OrgsEntityMappings
    {
        public static OrgDTO ToDTO(this Org source)
        {
            return new OrgDTO
            {
                ID = source.ID,
                Name = source.Name,
                Description = source.Description,
                AppUserID = source.AppUserID,
                AdminUserID = source.AdminUserID,
                User = source.User
            };
        }

        // When editing an org keep the existing creator and admin. They should not be overwritten.
        public static void MapTo(this Org source, Org dest)
        {
            dest.Name = source.Name;
            dest.Description = source.Description;
        }
    }
}

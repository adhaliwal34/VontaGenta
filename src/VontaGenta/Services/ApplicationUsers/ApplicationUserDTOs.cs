#nullable disable
using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public class GetApplicationUserDTO : RequestStatus
    {
        public ApplicationUser User { get; set; }
    }
}

using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public class GetTimeZonesDTO : RequestStatus
    {
        public List<AppTimeZone> List { get; set; } = [];
    }
}

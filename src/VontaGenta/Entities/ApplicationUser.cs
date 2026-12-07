
namespace VontaGenta.Entities
{
    public class ApplicationUser
    {
        public required string Id { get; set; }
        public string? FirstNames { get; set; }
        public string? LastName { get; set; }
        public int TimeZoneId { get; set; }
        public required AppTimeZone TimeZone { get; set; }
        public string Name { get { return FirstNames != null && LastName != null ? FirstNames + " " + LastName : ""; } }
    }
}

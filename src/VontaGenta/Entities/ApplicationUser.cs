#nullable disable

namespace VontaGenta.Entities
{
    /// <summary>
    /// A user of the app, without anything about how they log in. <see cref="AppUser"/> is their ASP.NET Identity account.
    /// </summary>
    public class ApplicationUser
    {
        public string Id { get; set; }
        public string FirstNames { get; set; }
        public string LastName { get; set; }
        public int TimeZoneId { get; set; }
        public AppTimeZone TimeZone { get; set; }
        public string Name { get { return FirstNames != null && LastName != null ? FirstNames + " " + LastName : ""; } }
    }
}

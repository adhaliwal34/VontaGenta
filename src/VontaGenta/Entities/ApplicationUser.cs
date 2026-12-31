#nullable disable

namespace VontaGenta.Entities
{
    /// <summary>
    /// A user of the app, without anything about how they log in. <see cref="AppUser"/> is their ASP.NET Identity account.
    /// Queries only load the details they need, so the email address and time zone may not be set.
    /// </summary>
    public class ApplicationUser
    {
        public string Id { get; set; }
        public string FirstNames { get; set; }
        public string LastName { get; set; }
        public string Email { get; set; }
        public int TimeZoneId { get; set; }
        public AppTimeZone TimeZone { get; set; }
        public string Name { get { return FirstNames != null && LastName != null ? FirstNames + " " + LastName : ""; } }
    }
}

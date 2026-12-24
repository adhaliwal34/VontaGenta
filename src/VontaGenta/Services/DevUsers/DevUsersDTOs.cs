namespace VontaGenta.Services
{
    /// <summary>One entry in the DevUsers list in configuration.</summary>
    public class DevUser
    {
        public string? Email { get; set; }
        public string? FirstNames { get; set; }
        public string? LastName { get; set; }
        public string? Password { get; set; }
        /// <summary>IANA ID. Europe/London if it's left out.</summary>
        public string? TimeZone { get; set; }
        /// <summary>Name of the org to join, created if there isn't one. No org if it's left out.</summary>
        public string? Org { get; set; }
        /// <summary>Whether to give the user the finance role when they join the org.</summary>
        public bool Finance { get; set; }
    }

    public class CreateDevUsersDTO : RequestStatus
    {
        /// <summary>What was done for each user, including any done before an error.</summary>
        public List<string> Messages { get; } = [];
    }
}

#nullable disable
using Newtonsoft.Json;

namespace VontaGenta.Entities
{
    public class Org
    {
        public int ID { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        /// <summary>The user who created the org.</summary>
        public string AppUserID { get; set; }
        /// <summary>The org's admin. Always a member of the org.</summary>
        public string AdminUserID { get; set; }
        [JsonIgnore]
        public virtual ApplicationUser User { get; set; }
        [JsonIgnore]
        public virtual ApplicationUser Admin { get; set; }

        public bool IsAdmin(string userId) => AdminUserID == userId;
    }
}

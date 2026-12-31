#nullable disable
using Newtonsoft.Json;

namespace VontaGenta.Entities
{
    public class Category
    {
        public int ID { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string AppUserID { get; set; }
        [JsonIgnore]
        public virtual ApplicationUser User { get; set; }
        public int OrgID { get; set; }
        [JsonIgnore]
        public virtual Org Org { get; set; }
    }
}

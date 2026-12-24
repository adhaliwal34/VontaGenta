#nullable disable
using System.ComponentModel.DataAnnotations;

namespace VontaGenta.Models
{
    public class OrgFinanceMembersViewModel
    {
        public int ID { get; set; }
        public string Name { get; set; }
        // For the field labels
        public OrgFinanceMemberViewModel Member { get; set; }
        public List<OrgFinanceMemberViewModel> Members { get; set; } = [];
    }

    public class OrgFinanceMemberViewModel
    {
        public string UserID { get; set; }
        public string Name { get; set; }
        public string Email { get; set; }
        /// <summary>The org's admin always has finance access, with or without the role.</summary>
        public bool IsAdmin { get; set; }
        [Display(Name = "Finance access")]
        public bool HasFinanceRole { get; set; }
    }
}

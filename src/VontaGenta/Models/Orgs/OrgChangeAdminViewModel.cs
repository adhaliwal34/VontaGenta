#nullable disable
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace VontaGenta.Models
{
    public class OrgChangeAdminViewModel
    {
        public int ID { get; set; }
        // Display only
        public string Name { get; set; }
        [Required(ErrorMessage = "Choose the new admin.")]
        [Display(Name = "New admin")]
        public string NewAdminUserID { get; set; }
        // The org's other members
        public List<SelectListItem> Members { get; set; } = [];
    }
}

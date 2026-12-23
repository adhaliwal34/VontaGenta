#nullable disable
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using VontaGenta.Entities;
namespace VontaGenta.Models
{
    public class ProjectFormViewModel : IHasClientsSelectLists
    {
        // The limits match the columns in the projects table.
        [Required]
        [MaxLength(255)]
        public string Name { get; set; }

        [MaxLength(1000)]
        public string Description { get; set; }

        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        [Required]
        [Display(Name = "Client")]
        public int ClientID { get; set; }
        public SelectList Clients { get; set; }
        public List<Client> ClientList { get; set; }

        public ProjectFormViewModel()
        {
            // TODO populate with user's timezone
            StartDate = DateTime.Today;
            EndDate = DateTime.Today.AddMonths(1);
        }
    }
}

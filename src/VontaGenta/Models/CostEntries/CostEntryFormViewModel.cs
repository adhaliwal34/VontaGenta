#nullable disable
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using VontaGenta.Entities;
namespace VontaGenta.Models
{
    public class CostEntryFormViewModel : IHasCategoriesSelectLists, IHasProjectsSelectLists, IHasCurrenciesSelectLists
    {
        [Required]
        [Display(Name = "Date")]
        public DateTime EntryDate { get; set; }

        // The limits match the columns in the costentries table.
        [Required]
        [MaxLength(255)]
        public string Name { get; set; }

        [MaxLength(1000)]
        public string Description { get; set; }

        public List<Category> CategoryList { get; set; }
        [Display(Name = "Category")]
        public int CategoryID { get; set; }
        public SelectList Categories { get; set; }
        [Required]
        [Range(-9999999.99, 9999999.99, ErrorMessage = "Amount must be between -9,999,999.99 and 9,999,999.99")]
        public decimal Amount { get; set; }
        [Required]
        [Display(Name = "Currency")]
        public int CurrencyID { get; set; }
        public List<Currency> CurrencyList { get; set; }
        public SelectList Currencies { get; set; }
        [Display(Name = "Project")]
        public int ProjectID { get; set; }
        public List<Project> ProjectList { get; set; }
        public SelectList Projects { get; set; }

        // For redirection
        public int? Year { get; set; }
        public int? Month { get; set; }
        // Redirection pagination fields
        public int? Page { get; set; }
        public int? ItemsPerPage { get; set; }

        public CostEntryFormViewModel()
        {
            EntryDate = DateTime.Today;
            ProjectList = [];
        }
    }
}

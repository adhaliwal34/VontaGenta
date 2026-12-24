using System.ComponentModel.DataAnnotations;
using VontaGenta.Models;

namespace VontaGenta.Tests
{
    public class ProjectFormViewModelTests
    {
        [Theory]
        [InlineData(255, 1000, null)]
        [InlineData(0, 1000, nameof(ProjectFormViewModel.Name))]
        [InlineData(256, 1000, nameof(ProjectFormViewModel.Name))]
        [InlineData(255, 1001, nameof(ProjectFormViewModel.Description))]
        public void AMissingNameOrTextLongerThanItsColumnIsInvalid(int nameLength, int descriptionLength, string? invalidField)
        {
            var vm = new ProjectFormViewModel { Name = new string('n', nameLength), Description = new string('d', descriptionLength) };
            var results = new List<ValidationResult>();

            Validator.TryValidateObject(vm, new ValidationContext(vm), results, validateAllProperties: true);

            string[] expected = invalidField == null ? [] : [invalidField];
            Assert.Equal(expected, results.SelectMany(r => r.MemberNames));
        }
    }
}

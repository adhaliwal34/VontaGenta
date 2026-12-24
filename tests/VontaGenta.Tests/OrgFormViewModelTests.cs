using System.ComponentModel.DataAnnotations;
using VontaGenta.Models;

namespace VontaGenta.Tests
{
    public class OrgFormViewModelTests
    {
        [Theory]
        [InlineData(255, 1000, null)]
        [InlineData(256, 1000, nameof(OrgFormViewModel.Name))]
        [InlineData(255, 1001, nameof(OrgFormViewModel.Description))]
        public void TextLongerThanItsColumnIsInvalid(int nameLength, int descriptionLength, string? invalidField)
        {
            // The create form's fields are inherited by the edit form
            var vm = new OrgEditViewModel { Name = new string('n', nameLength), Description = new string('d', descriptionLength) };
            var results = new List<ValidationResult>();

            Validator.TryValidateObject(vm, new ValidationContext(vm), results, validateAllProperties: true);

            string[] expected = invalidField == null ? [] : [invalidField];
            Assert.Equal(expected, results.SelectMany(r => r.MemberNames));
        }
    }
}

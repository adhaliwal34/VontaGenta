using System.ComponentModel.DataAnnotations;
using System.Globalization;
using VontaGenta.Models;

namespace VontaGenta.Tests
{
    public class CostEntryFormViewModelTests
    {
        [Theory]
        [InlineData(255, 1000, null)]
        [InlineData(0, 1000, nameof(CostEntryFormViewModel.Name))]
        [InlineData(256, 1000, nameof(CostEntryFormViewModel.Name))]
        [InlineData(255, 1001, nameof(CostEntryFormViewModel.Description))]
        public void AMissingNameOrTextLongerThanItsColumnIsInvalid(int nameLength, int descriptionLength, string? invalidField)
        {
            var vm = new CostEntryFormViewModel { Name = new string('n', nameLength), Description = new string('d', descriptionLength) };

            AssertInvalidField(vm, invalidField);
        }

        [Theory]
        [InlineData("9999999.99", null)]
        [InlineData("-9999999.99", null)]
        [InlineData("10000000", nameof(CostEntryFormViewModel.Amount))]
        [InlineData("-10000000", nameof(CostEntryFormViewModel.Amount))]
        public void AnAmountTooLargeForItsColumnIsInvalid(string amount, string? invalidField)
        {
            var vm = new CostEntryFormViewModel { Name = "Cost entry", Amount = decimal.Parse(amount, CultureInfo.InvariantCulture) };

            AssertInvalidField(vm, invalidField);
        }

        private static void AssertInvalidField(CostEntryFormViewModel vm, string? invalidField)
        {
            var results = new List<ValidationResult>();

            Validator.TryValidateObject(vm, new ValidationContext(vm), results, validateAllProperties: true);

            string[] expected = invalidField == null ? [] : [invalidField];
            Assert.Equal(expected, results.SelectMany(r => r.MemberNames));
        }
    }
}

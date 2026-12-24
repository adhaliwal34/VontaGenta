using System.ComponentModel.DataAnnotations;
using VontaGenta.Models;

namespace VontaGenta.Tests
{
    public class TimesheetFormViewModelTests
    {
        [Theory]
        [InlineData(false, false, null)]
        [InlineData(true, true, null)]
        [InlineData(true, false, nameof(TimesheetFormViewModel.TimeEnd))]
        [InlineData(false, true, nameof(TimesheetFormViewModel.DateEnd))]
        public void AnEndDateAndEndTimeAreOnlyValidTogether(bool hasDateEnd, bool hasTimeEnd, string? invalidField)
        {
            var end = new DateTime(2026, 12, 24, 10, 0, 0);
            var vm = new TimesheetFormViewModel
            {
                Name = "Timesheet",
                DateEnd = hasDateEnd ? end : null,
                TimeEnd = hasTimeEnd ? end : null
            };
            var results = new List<ValidationResult>();

            Validator.TryValidateObject(vm, new ValidationContext(vm), results, validateAllProperties: true);

            string[] expected = invalidField == null ? [] : [invalidField];
            Assert.Equal(expected, results.SelectMany(r => r.MemberNames));
        }
    }
}

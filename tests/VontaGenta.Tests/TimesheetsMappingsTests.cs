using VontaGenta.Entities;
using VontaGenta.Mapping;
using VontaGenta.Models;

namespace VontaGenta.Tests
{
    public class TimesheetsMappingsTests
    {
        private readonly DateTime _start = new(2026, 12, 23, 9, 15, 42);

        [Fact]
        public void TheFormSplitsTheTimesAndPutsThemBackTogetherToTheMinute()
        {
            // Past midnight, so the end date differs from the start date
            var timesheet = CreateTimesheet(new(2026, 12, 24, 0, 30, 59));
            var vm = new TimesheetFormViewModel();
            var saved = new Timesheet();

            timesheet.MapTo(vm);
            vm.MapTo(saved);

            Assert.Equal(new DateTime(2026, 12, 23), vm.DateStart);
            Assert.Equal(new DateTime(2026, 12, 23, 9, 15, 0), saved.DateTimeStart);
            Assert.Equal(new DateTime(2026, 12, 24, 0, 30, 0), saved.DateTimeEnd);
            Assert.Equal("Timesheet", saved.Name);
            Assert.Equal("Notes", saved.Description);
            Assert.Equal(5, saved.ProjectID);
        }

        [Fact]
        public void AnOpenTimesheetStaysOpenInTheFormAndDetails()
        {
            var timesheet = CreateTimesheet(null);
            // Values from an earlier end, which must be cleared
            var form = new TimesheetFormViewModel { DateEnd = _start, TimeEnd = _start };
            var details = new TimesheetDetailsViewModel { DateEnd = _start, TimeEnd = _start };

            timesheet.MapTo(form);
            timesheet.MapTo(details);

            Assert.Null(form.DateEnd);
            Assert.Null(form.TimeEnd);
            Assert.Null(details.DateEnd);
            Assert.Null(details.TimeEnd);
        }

        [Fact]
        public void TheDetailsShowTheProjectAndTheTimesToTheMinute()
        {
            var timesheet = CreateTimesheet(new(2026, 12, 23, 10, 0, 30));
            timesheet.Project = new Project { Name = "Website" };
            var details = new TimesheetDetailsViewModel();

            timesheet.MapTo(details);

            Assert.Equal("Website", details.ProjectName);
            Assert.Equal(new DateTime(2026, 12, 23, 9, 15, 0), details.TimeStart);
            Assert.Equal(new DateTime(2026, 12, 23), details.DateEnd);
            Assert.Equal(new DateTime(2026, 12, 23, 10, 0, 0), details.TimeEnd);
        }

        private Timesheet CreateTimesheet(DateTime? end) =>
            new() { Name = "Timesheet", Description = "Notes", ProjectID = 5, DateTimeStart = _start, DateTimeEnd = end };
    }
}

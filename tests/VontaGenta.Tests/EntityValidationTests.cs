using VontaGenta.Entities;

namespace VontaGenta.Tests
{
    public class EntityValidationTests
    {
        private readonly DateTime _start = new(2026, 12, 23, 9, 0, 0);

        [Theory]
        [InlineData(null)]
        [InlineData(0)]
        [InlineData(30)]
        public void ATimesheetCanBeOpenOrEndAtOrAfterItsStart(int? minutes)
        {
            var timesheet = CreateTimesheet();
            timesheet.DateTimeEnd = minutes == null ? null : _start.AddMinutes(minutes.Value);

            Assert.False(timesheet.Validate().Any());
        }

        [Fact]
        public void ATimesheetCannotEndBeforeItStarts()
        {
            var timesheet = CreateTimesheet();
            timesheet.DateTimeEnd = _start.AddMinutes(-1);

            var error = Assert.Single(timesheet.Validate().GetErrors());

            Assert.Equal("DateTimeEnd", error.Key);
        }

        [Fact]
        public void AnEmptyTimesheetReportsEveryMissingField()
        {
            var errors = new Timesheet().Validate().GetErrors();

            Assert.Equal(["AppUserID", "DateTimeStart", "Name", "ProjectID"], errors.Select(e => e.Key).Order());
        }

        [Fact]
        public void AnEmptyRevenueReportsEveryMissingField()
        {
            var errors = new Revenue().Validate().GetErrors();

            Assert.Equal(["AppUserID", "ProjectID"], errors.Select(e => e.Key).Order());
        }

        [Fact]
        public void ARevenueWithAProjectAndOwnerIsValid()
        {
            Assert.False(new Revenue { ProjectID = 5, AppUserID = "user-1" }.Validate().Any());
        }

        private Timesheet CreateTimesheet() =>
            new() { Name = "Timesheet", ProjectID = 5, AppUserID = "user-1", DateTimeStart = _start };
    }
}

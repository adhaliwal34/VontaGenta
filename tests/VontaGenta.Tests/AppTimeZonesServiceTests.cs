using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class AppTimeZonesServiceTests
    {
        private const string London = "Europe/London";

        // The real helper, so the tests cover the clock changes too
        private readonly AppTimeZonesService _service = new(new AppTimeZonesHelper());

        [Theory]
        [InlineData(1, 9)]
        [InlineData(7, 10)]
        public void BothTimesAreConvertedFromUtc(int month, int expectedHour)
        {
            var timesheet = CreateTimesheet(new(2026, month, 15, 9, 0, 0), new(2026, month, 15, 9, 30, 0));

            _service.ConvertFromUtcToTimeZone(London, timesheet);

            Assert.Equal(new DateTime(2026, month, 15, expectedHour, 0, 0), timesheet.DateTimeStart);
            Assert.Equal(new DateTime(2026, month, 15, expectedHour, 30, 0), timesheet.DateTimeEnd);
        }

        [Theory]
        [InlineData(1, 9)]
        [InlineData(7, 8)]
        public void BothTimesAreConvertedToUtc(int month, int expectedHour)
        {
            var timesheet = CreateTimesheet(new(2026, month, 15, 9, 0, 0), new(2026, month, 15, 9, 30, 0));

            _service.ConvertFromTimeZoneToUtc(London, timesheet);

            Assert.Equal(new DateTime(2026, month, 15, expectedHour, 0, 0), timesheet.DateTimeStart);
            Assert.Equal(new DateTime(2026, month, 15, expectedHour, 30, 0), timesheet.DateTimeEnd);
        }

        [Fact]
        public void AnOpenTimesheetStaysOpen()
        {
            var timesheet = CreateTimesheet(new(2026, 7, 15, 9, 0, 0), null);

            _service.ConvertFromTimeZoneToUtc(London, timesheet);
            _service.ConvertFromUtcToTimeZone(London, timesheet);

            Assert.Equal(new DateTime(2026, 7, 15, 9, 0, 0), timesheet.DateTimeStart);
            Assert.Null(timesheet.DateTimeEnd);
        }

        [Fact]
        public void ATimeSkippedWhenTheClocksGoForwardMovesOnAnHour()
        {
            // 01:30 doesn't exist on this day in London, so it's read as 02:30 BST
            var utc = _service.ConvertFromTimeZoneToUtc(London, new DateTime(2026, 3, 29, 1, 30, 0));

            Assert.Equal(new DateTime(2026, 3, 29, 1, 30, 0), utc);
            Assert.Equal(new DateTime(2026, 3, 29, 2, 30, 0), _service.ConvertFromUtcToTimeZone(London, utc));
        }

        [Fact]
        public void ATimeRepeatedWhenTheClocksGoBackIsTheFirstOne()
        {
            var utc = _service.ConvertFromTimeZoneToUtc(London, new DateTime(2026, 10, 25, 1, 30, 0));

            Assert.Equal(new DateTime(2026, 10, 25, 0, 30, 0), utc);
        }

        [Fact]
        public void AUtcTimeHasNoKindSoItIsSavedAsItIs()
        {
            var utc = _service.ConvertFromTimeZoneToUtc(London, new DateTime(2026, 7, 15, 9, 0, 0));

            Assert.Equal(DateTimeKind.Unspecified, utc.Kind);
        }

        private static Timesheet CreateTimesheet(DateTime start, DateTime? end) =>
            new() { DateTimeStart = start, DateTimeEnd = end };
    }
}

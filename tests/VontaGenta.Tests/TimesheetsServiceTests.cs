using System.Data;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class TimesheetsServiceTests
    {
        private const int OrgId = 7;
        private const int TimesheetId = 3;
        private const string UserId = "user-1";
        private const string TimeZoneId = "Etc/UTC";
        private const string ProjectNotFoundMessage = "Error: Project not found";

        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<ITimesheetsRepo> _timesheets = new();
        private readonly Mock<IAppTimeZonesService> _timeZones = new();
        private readonly Mock<ILogger<TimesheetsService>> _logger = new();
        private readonly InvalidOperationException _exception = new("Database down");
        private readonly Timesheet _timesheet = new() { ID = TimesheetId, AppUserID = UserId, OrgID = OrgId, ProjectID = 5, Name = "Timesheet", DateTimeStart = new(2026, 12, 23, 9, 0, 0) };
        private readonly DateTime _date = new(2026, 12, 23);
        private readonly TimesheetsService _service;

        public TimesheetsServiceTests()
        {
            // Convert single dates for real, so the tests cover the user's time zone
            var helper = new AppTimeZonesHelper();
            _timeZones.Setup(t => t.ConvertFromTimeZoneToUtc(It.IsAny<string>(), It.IsAny<DateTime>()))
                .Returns((string timeZone, DateTime date) => helper.ConvertFromTimeZoneToUtc(date, timeZone));
            _timeZones.Setup(t => t.ConvertFromUtcToTimeZone(It.IsAny<string>(), It.IsAny<DateTime>()))
                .Returns((string timeZone, DateTime date) => helper.ConvertFromUtcToTimeZone(date, timeZone));

            _unitOfWork.Setup(u => u.Timesheets).Returns(_timesheets.Object);
            _service = new TimesheetsService(_timeZones.Object, _unitOfWork.Object, _logger.Object);

            _timesheets.Setup(r => r.GetTimesheet(TimesheetId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(_timesheet);
        }

        [Fact]
        public async Task GetTimesheetsReportsADatabaseError()
        {
            _timesheets.Setup(r => r.GetTimesheetsForOrgAndUser(OrgId, UserId, _date, _date.AddDays(1).AddSeconds(-1), It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.GetTimesheets(OrgId, _date, TimeZoneId, UserId, CancellationToken.None);

            Assert.Equal("Error on getting timesheets", dto.AppError);
            Assert.Empty(dto.List);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Theory]
        [InlineData("Etc/UTC", "2026-12-23", "2026-12-23T00:00:00", "2026-12-23T23:59:59")]
        [InlineData("Asia/Singapore", "2026-12-23", "2026-12-22T16:00:00", "2026-12-23T15:59:59")]
        // The clocks change on these days, so they are 23 and 25 hours long
        [InlineData("Europe/London", "2026-03-29", "2026-03-29T00:00:00", "2026-03-29T22:59:59")]
        [InlineData("Europe/London", "2026-10-25", "2026-10-24T23:00:00", "2026-10-25T23:59:59")]
        public async Task GetTimesheetsLooksUpTheDayInTheUsersTimeZone(string timeZoneId, string day, string utcFrom, string utcTo)
        {
            // A time on the chosen date is ignored
            var chosen = ParseDate(day).AddHours(13);
            SetUpList(ParseDate(utcFrom), ParseDate(utcTo));

            var dto = await _service.GetTimesheets(OrgId, chosen, timeZoneId, UserId, CancellationToken.None);

            Assert.Same(_timesheet, Assert.Single(dto.List));
            Assert.Equal(ParseDate(day), dto.FromDate);
        }

        [Fact]
        public async Task GetTimesheetsDefaultsToTheUsersToday()
        {
            // Already the 24th for the user, but still the 23rd in UTC
            _timeZones.Setup(t => t.ConvertFromUtcToTimeZone("Asia/Singapore", It.IsAny<DateTime>()))
                .Returns(new DateTime(2026, 12, 24, 7, 0, 0));
            SetUpList(new(2026, 12, 23, 16, 0, 0), new(2026, 12, 24, 15, 59, 59));

            var dto = await _service.GetTimesheets(OrgId, null, "Asia/Singapore", UserId, CancellationToken.None);

            Assert.Same(_timesheet, Assert.Single(dto.List));
            Assert.Equal(new DateTime(2026, 12, 24), dto.FromDate);
        }

        [Theory]
        [InlineData(null, "2026-12-24T07:05:09")]
        [InlineData("2026-12-24", "2026-12-24T07:05:09")]
        [InlineData("2026-12-20", "2026-12-20T07:05:09")]
        public void ANewTimesheetStartsOnTheChosenDayAtTheUsersCurrentTime(string? date, string start)
        {
            _timeZones.Setup(t => t.ConvertFromUtcToTimeZone("Asia/Singapore", It.IsAny<DateTime>()))
                .Returns(new DateTime(2026, 12, 24, 7, 5, 9, 123));

            var dto = _service.GetNewTimesheet(UserId, "Asia/Singapore", date == null ? null : ParseDate(date));

            Assert.Equal(ParseDate(start), dto.Timesheet.DateTimeStart);
        }

        [Fact]
        public async Task GetTimesheetReportsADatabaseErrorNotNotFound()
        {
            _timesheets.Setup(r => r.GetTimesheetAndRelatedFields(TimesheetId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.GetTimesheetAndRelatedFieldsById(OrgId, TimesheetId, TimeZoneId, CancellationToken.None);

            Assert.Equal("Error on getting timesheet", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task AnErrorStartingTheTransactionIsHandledToo()
        {
            // The transaction may already be open when setting the active org fails
            _unitOfWork.Setup(u => u.BeginTransactionAsync(OrgId, It.IsAny<IsolationLevel>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(_exception);

            var dto = await _service.SaveTimesheet(OrgId, _timesheet, UserId, TimeZoneId, CancellationToken.None);

            Assert.Equal("Error on save", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task SaveTimesheetRollsBackWhenTheRepoThrows()
        {
            _timesheets.Setup(r => r.SaveTimesheet(_timesheet, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.SaveTimesheet(OrgId, _timesheet, UserId, TimeZoneId, CancellationToken.None);

            Assert.Equal("Error on save", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateTimesheetRollsBackWhenTheRepoThrows()
        {
            _timesheets.Setup(r => r.UpdateTimesheet(_timesheet, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.UpdateTimesheet(OrgId, _timesheet, UserId, TimeZoneId, CancellationToken.None);

            Assert.Equal("Error on update", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteTimesheetRollsBackWhenTheRepoThrows()
        {
            _timesheets.Setup(r => r.DeleteTimesheet(TimesheetId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.DeleteTimesheet(OrgId, TimesheetId, UserId, CancellationToken.None);

            Assert.Equal("Error on delete", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task SaveTimesheetReportsAMissingProject()
        {
            // The repo inserts nothing when the project isn't in the active org
            _timesheets.Setup(r => r.SaveTimesheet(_timesheet, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.SaveTimesheet(OrgId, _timesheet, UserId, TimeZoneId, CancellationToken.None);

            Assert.Equal(ProjectNotFoundMessage, dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateTimesheetReturnsNotFoundWhenTheTimesheetHasJustBeenDeleted()
        {
            // It was still there when the service checked its creator
            _timesheets.Setup(r => r.UpdateTimesheet(_timesheet, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.UpdateTimesheet(OrgId, _timesheet, UserId, TimeZoneId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteTimesheetReturnsNotFoundWhenTheTimesheetHasJustBeenDeleted()
        {
            // It was still there when the service checked its creator
            _timesheets.Setup(r => r.DeleteTimesheet(TimesheetId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.DeleteTimesheet(OrgId, TimesheetId, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task AnotherUsersTimesheetCanBeViewedButNotChanged()
        {
            _timesheet.AppUserID = "user-2";
            _timesheets.Setup(r => r.GetTimesheetAndRelatedFields(TimesheetId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(_timesheet);

            var getDto = await _service.GetTimesheetAndRelatedFieldsById(OrgId, TimesheetId, TimeZoneId, CancellationToken.None);
            var updateDto = await _service.UpdateTimesheet(OrgId, _timesheet, UserId, TimeZoneId, CancellationToken.None);
            var deleteDto = await _service.DeleteTimesheet(OrgId, TimesheetId, UserId, CancellationToken.None);

            Assert.True(getDto.IsSuccess);
            Assert.Same(_timesheet, getDto.Timesheet);
            Assert.Equal("Error: Not found", updateDto.AppError);
            Assert.Equal("Error: Not found", deleteDto.AppError);
            _timesheets.Verify(r => r.UpdateTimesheet(It.IsAny<Timesheet>(), It.IsAny<CancellationToken>(), null), Times.Never);
            _timesheets.Verify(r => r.DeleteTimesheet(It.IsAny<int>(), It.IsAny<CancellationToken>(), null), Times.Never);
        }

        [Fact]
        public async Task UpdateTimesheetReportsAMissingProject()
        {
            var exception = new PostgresException("Database error", "ERROR", "ERROR", PostgresErrorCodes.ForeignKeyViolation);
            _timesheets.Setup(r => r.UpdateTimesheet(_timesheet, It.IsAny<CancellationToken>(), null)).ThrowsAsync(exception);

            var dto = await _service.UpdateTimesheet(OrgId, _timesheet, UserId, TimeZoneId, CancellationToken.None);

            Assert.Equal(ProjectNotFoundMessage, dto.AppError);
            VerifyLogged(LogLevel.Warning, exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task AnErrorConvertingTheTimesIsLoggedAndNothingIsSaved()
        {
            _timeZones.Setup(t => t.ConvertFromTimeZoneToUtc(TimeZoneId, _timesheet)).Throws(_exception);

            var saveDto = await _service.SaveTimesheet(OrgId, _timesheet, UserId, TimeZoneId, CancellationToken.None);
            var updateDto = await _service.UpdateTimesheet(OrgId, _timesheet, UserId, TimeZoneId, CancellationToken.None);

            Assert.Equal("Error on save", saveDto.AppError);
            Assert.Equal("Error on update", updateDto.AppError);
            _logger.Verify(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), _exception,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Exactly(2));
            _timesheets.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task SaveTimesheetSetsTheCreatorAndOrg()
        {
            _timesheet.AppUserID = "user-2";
            _timesheet.OrgID = 8;
            _timesheets.Setup(r => r.SaveTimesheet(_timesheet, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.SaveTimesheet(OrgId, _timesheet, UserId, TimeZoneId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal("Item saved", dto.Status);
            Assert.Equal(UserId, _timesheet.AppUserID);
            Assert.Equal(OrgId, _timesheet.OrgID);
            VerifyCommitted();
        }

        [Fact]
        public async Task GetTimesheetReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _timesheets.Setup(r => r.GetTimesheetAndRelatedFields(TimesheetId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((Timesheet?)null);

            var dto = await _service.GetTimesheetAndRelatedFieldsById(OrgId, TimesheetId, TimeZoneId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
        }

        [Fact]
        public async Task UpdateTimesheetReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _timesheets.Setup(r => r.GetTimesheet(TimesheetId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((Timesheet?)null);

            var dto = await _service.UpdateTimesheet(OrgId, _timesheet, UserId, TimeZoneId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteTimesheetReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _timesheets.Setup(r => r.GetTimesheet(TimesheetId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((Timesheet?)null);

            var dto = await _service.DeleteTimesheet(OrgId, TimesheetId, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateTimesheetCommitsAndReportsTheStatus()
        {
            _timesheets.Setup(r => r.UpdateTimesheet(_timesheet, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.UpdateTimesheet(OrgId, _timesheet, UserId, TimeZoneId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal("Item updated", dto.Status);
            VerifyCommitted();
        }

        [Fact]
        public async Task DeleteTimesheetCommitsAndReportsTheStatus()
        {
            _timesheets.Setup(r => r.DeleteTimesheet(TimesheetId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.DeleteTimesheet(OrgId, TimesheetId, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal("Item deleted", dto.Status);
            VerifyCommitted();
        }

        [Fact]
        public async Task SaveTimesheetReportsValidationErrorsWithoutSaving()
        {
            _timesheet.ProjectID = 0;

            var dto = await _service.SaveTimesheet(OrgId, _timesheet, UserId, TimeZoneId, CancellationToken.None);

            Assert.Equal("Error on save", dto.AppError);
            Assert.Equal("ProjectID", Assert.Single(dto.AppErrorList).Key);
            VerifyNoTransaction();
        }

        [Fact]
        public async Task UpdateTimesheetReportsValidationErrorsWithoutSaving()
        {
            _timesheet.ProjectID = 0;

            var dto = await _service.UpdateTimesheet(OrgId, _timesheet, UserId, TimeZoneId, CancellationToken.None);

            Assert.Equal("Error on update", dto.AppError);
            Assert.Equal("ProjectID", Assert.Single(dto.AppErrorList).Key);
            VerifyNoTransaction();
        }

        [Theory]
        [InlineData(null)]
        [InlineData(0)]
        [InlineData(-1)]
        public async Task AnInvalidIdIsNotFound(int? id)
        {
            var getDto = await _service.GetTimesheetAndRelatedFieldsById(OrgId, id, TimeZoneId, CancellationToken.None);
            var deleteDto = await _service.DeleteTimesheet(OrgId, id, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", getDto.AppError);
            Assert.Equal("Error: Not found", deleteDto.AppError);
            VerifyNoTransaction();
        }

        [Fact]
        public async Task GetTimesheetsAddsUpTheTimePerProject()
        {
            var website = new Project { ID = 5, Name = "Website" };
            var app = new Project { ID = 6, Name = "App" };
            var start = _date.AddHours(9);
            _timesheets.Setup(r => r.GetTimesheetsForOrgAndUser(OrgId, UserId, _date, _date.AddDays(1).AddSeconds(-1), It.IsAny<CancellationToken>(), null)).ReturnsAsync(
            [
                new() { ID = 1, Project = website, DateTimeStart = start, DateTimeEnd = start.AddMinutes(90) },
                new() { ID = 2, Project = website, DateTimeStart = start, DateTimeEnd = start.AddMinutes(45) },
                new() { ID = 3, Project = app, DateTimeStart = start, DateTimeEnd = start.AddMinutes(5) },
                // Still open, so it has no duration
                new() { ID = 4, Project = app, DateTimeStart = start },
            ]);

            var dto = await _service.GetTimesheets(OrgId, _date, TimeZoneId, UserId, CancellationToken.None);

            Assert.Equal(
                new Dictionary<string, TimeSpan> { ["5:Website"] = new(2, 15, 0), ["6:App"] = new(0, 5, 0) },
                dto.TotalTimePerProject);
            Assert.Equal(
                new Dictionary<int, string> { [1] = "01:30", [2] = "00:45", [3] = "00:05" },
                dto.TimesheetDuration);
            VerifyCommitted();
        }

        [Fact]
        public async Task ACancelledRequestIsRolledBackAndRethrown()
        {
            _timesheets.Setup(r => r.DeleteTimesheet(TimesheetId, It.IsAny<CancellationToken>(), null))
                .ThrowsAsync(new OperationCanceledException());

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                _service.DeleteTimesheet(OrgId, TimesheetId, UserId, new CancellationToken(canceled: true)));

            VerifyRolledBack();
            _logger.VerifyNoOtherCalls();
        }

        // The exception was logged once, at this level, and nothing else was logged
        private static DateTime ParseDate(string date) => DateTime.Parse(date, CultureInfo.InvariantCulture);

        private void SetUpList(DateTime utcFrom, DateTime utcTo) =>
            _timesheets.Setup(r => r.GetTimesheetsForOrgAndUser(OrgId, UserId, utcFrom, utcTo, It.IsAny<CancellationToken>(), null))
                .ReturnsAsync([_timesheet]);

        private void VerifyLogged(LogLevel level, Exception exception)
        {
            _logger.Verify(l => l.Log(level, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), exception,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
            _logger.VerifyNoOtherCalls();
        }

        private void VerifyRolledBack()
        {
            _unitOfWork.Verify(u => u.BeginTransactionAsync(OrgId, It.IsAny<IsolationLevel>(), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(u => u.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWork.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        private void VerifyCommitted()
        {
            _unitOfWork.Verify(u => u.BeginTransactionAsync(OrgId, It.IsAny<IsolationLevel>(), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        private void VerifyNoTransaction() =>
            _unitOfWork.Verify(u => u.BeginTransactionAsync(It.IsAny<int>(), It.IsAny<IsolationLevel>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}

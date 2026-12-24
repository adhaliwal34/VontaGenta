using System.Data;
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
    }
}

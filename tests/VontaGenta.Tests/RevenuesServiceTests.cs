using System.Data;
using Microsoft.Extensions.Logging;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class RevenuesServiceTests
    {
        private const int OrgId = 7;
        private const int RevenueId = 3;
        private const string UserId = "user-1";
        private const string TimeZoneId = "Asia/Singapore";
        private const string ParentNotFoundMessage = "Error: Project or currency not found";

        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<IRevenuesRepo> _revenues = new();
        private readonly Mock<IAppTimeZonesService> _timeZones = new();
        private readonly Mock<ILogger<RevenuesService>> _logger = new();
        private readonly InvalidOperationException _exception = new("Database down");
        private readonly Revenue _revenue = new() { ID = RevenueId, AppUserID = UserId, OrgID = OrgId, ProjectID = 5, CurrencyID = 7, Description = "Revenue" };
        private readonly DateTime _date = new(2026, 12, 23);
        private readonly RevenuesService _service;

        public RevenuesServiceTests()
        {
            _unitOfWork.Setup(u => u.Revenues).Returns(_revenues.Object);
            _service = new RevenuesService(_timeZones.Object, _unitOfWork.Object, _logger.Object);

            _revenues.Setup(r => r.GetRevenue(RevenueId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(_revenue);
            SetFinanceAccess(true);
        }

        [Fact]
        public async Task GetRevenuesReportsADatabaseError()
        {
            _revenues.Setup(r => r.GetRevenuesForOrg(OrgId, _date, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.GetRevenues(OrgId, _date, "Etc/UTC", UserId, CancellationToken.None);

            Assert.Equal("Error on getting revenues", dto.AppError);
            Assert.Empty(dto.List);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task GetRevenueReportsADatabaseErrorNotNotFound()
        {
            _revenues.Setup(r => r.GetRevenueAndRelatedFields(RevenueId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.GetRevenueAndRelatedFieldsById(OrgId, RevenueId, UserId, CancellationToken.None);

            Assert.Equal("Error on getting revenue", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task AnErrorStartingTheTransactionIsHandledToo()
        {
            // The transaction may already be open when setting the active org fails
            _unitOfWork.Setup(u => u.BeginTransactionAsync(OrgId, It.IsAny<IsolationLevel>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(_exception);

            var dto = await _service.SaveRevenue(OrgId, _revenue, UserId, CancellationToken.None);

            Assert.Equal("Error on save", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task SaveRevenueRollsBackWhenTheRepoThrows()
        {
            _revenues.Setup(r => r.SaveRevenue(_revenue, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.SaveRevenue(OrgId, _revenue, UserId, CancellationToken.None);

            Assert.Equal("Error on save", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateRevenueRollsBackWhenTheRepoThrows()
        {
            _revenues.Setup(r => r.UpdateRevenue(_revenue, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.UpdateRevenue(OrgId, _revenue, UserId, CancellationToken.None);

            Assert.Equal("Error on update", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteRevenueRollsBackWhenTheRepoThrows()
        {
            _revenues.Setup(r => r.DeleteRevenue(RevenueId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.DeleteRevenue(OrgId, RevenueId, UserId, CancellationToken.None);

            Assert.Equal("Error on delete", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task SaveRevenueReportsAMissingProject()
        {
            // The repo inserts nothing when the project isn't in the active org
            _revenues.Setup(r => r.SaveRevenue(_revenue, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.SaveRevenue(OrgId, _revenue, UserId, CancellationToken.None);

            Assert.Equal(ParentNotFoundMessage, dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateRevenueReturnsNotFoundWhenTheRevenueHasJustBeenDeleted()
        {
            // It was still there when the service loaded it
            _revenues.Setup(r => r.UpdateRevenue(_revenue, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.UpdateRevenue(OrgId, _revenue, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteRevenueReturnsNotFoundWhenTheRevenueHasJustBeenDeleted()
        {
            // It was still there when the service loaded it
            _revenues.Setup(r => r.DeleteRevenue(RevenueId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.DeleteRevenue(OrgId, RevenueId, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task AFinanceMemberCanUseAnotherUsersRevenue()
        {
            _revenue.AppUserID = "user-2";
            _revenues.Setup(r => r.GetRevenueAndRelatedFields(RevenueId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(_revenue);
            _revenues.Setup(r => r.UpdateRevenue(_revenue, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);
            _revenues.Setup(r => r.DeleteRevenue(RevenueId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var getDto = await _service.GetRevenueAndRelatedFieldsById(OrgId, RevenueId, UserId, CancellationToken.None);
            var updateDto = await _service.UpdateRevenue(OrgId, _revenue, UserId, CancellationToken.None);
            var deleteDto = await _service.DeleteRevenue(OrgId, RevenueId, UserId, CancellationToken.None);

            Assert.Same(_revenue, getDto.Revenue);
            Assert.Equal("Item updated", updateDto.Status);
            Assert.Equal("Item deleted", deleteDto.Status);
        }

        [Fact]
        public async Task AUserWithoutFinanceAccessIsRefusedEvenForTheirOwnRevenue()
        {
            SetFinanceAccess(false);

            var listDto = await _service.GetRevenues(OrgId, _date, "Etc/UTC", UserId, CancellationToken.None);
            var getDto = await _service.GetRevenueAndRelatedFieldsById(OrgId, RevenueId, UserId, CancellationToken.None);
            var saveDto = await _service.SaveRevenue(OrgId, _revenue, UserId, CancellationToken.None);
            var updateDto = await _service.UpdateRevenue(OrgId, _revenue, UserId, CancellationToken.None);
            var deleteDto = await _service.DeleteRevenue(OrgId, RevenueId, UserId, CancellationToken.None);

            Assert.All([listDto.AppError, getDto.AppError, saveDto.AppError, updateDto.AppError, deleteDto.AppError],
                error => Assert.Equal("Error: Action not allowed", error));
            // Nothing was read or written
            _revenues.VerifyNoOtherCalls();
            _unitOfWork.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWork.Verify(u => u.RollbackAsync(CancellationToken.None), Times.Exactly(5));
        }

        [Fact]
        public async Task SaveRevenueReportsAMissingCurrency()
        {
            var exception = new PostgresException("Database error", "ERROR", "ERROR", PostgresErrorCodes.ForeignKeyViolation);
            _revenues.Setup(r => r.SaveRevenue(_revenue, It.IsAny<CancellationToken>(), null)).ThrowsAsync(exception);

            var dto = await _service.SaveRevenue(OrgId, _revenue, UserId, CancellationToken.None);

            Assert.Equal(ParentNotFoundMessage, dto.AppError);
            VerifyLogged(LogLevel.Warning, exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateRevenueReportsAMissingProjectOrCurrency()
        {
            var exception = new PostgresException("Database error", "ERROR", "ERROR", PostgresErrorCodes.ForeignKeyViolation);
            _revenues.Setup(r => r.UpdateRevenue(_revenue, It.IsAny<CancellationToken>(), null)).ThrowsAsync(exception);

            var dto = await _service.UpdateRevenue(OrgId, _revenue, UserId, CancellationToken.None);

            Assert.Equal(ParentNotFoundMessage, dto.AppError);
            VerifyLogged(LogLevel.Warning, exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task GetRevenuesReturnsTheListForTheDate()
        {
            _revenues.Setup(r => r.GetRevenuesForOrg(OrgId, _date, It.IsAny<CancellationToken>(), null)).ReturnsAsync([_revenue]);

            var dto = await _service.GetRevenues(OrgId, _date, TimeZoneId, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Same(_revenue, Assert.Single(dto.List));
            VerifyCommitted();
        }

        [Fact]
        public async Task GetRevenuesDefaultsToTheUsersToday()
        {
            SetUserNow();
            _revenues.Setup(r => r.GetRevenuesForOrg(OrgId, new DateTime(2026, 12, 24), It.IsAny<CancellationToken>(), null)).ReturnsAsync([_revenue]);

            var dto = await _service.GetRevenues(OrgId, null, TimeZoneId, UserId, CancellationToken.None);

            Assert.Same(_revenue, Assert.Single(dto.List));
            Assert.Equal(new DateTime(2026, 12, 24), dto.AppDate);
        }

        [Theory]
        [InlineData(null, 24)]
        [InlineData(20, 20)]
        public void ANewRevenueIsForTheChosenDayOrTheUsersToday(int? chosenDay, int expectedDay)
        {
            SetUserNow();
            DateTime? chosen = chosenDay == null ? null : new DateTime(2026, 12, chosenDay.Value);

            var dto = _service.GetNewRevenue(UserId, TimeZoneId, chosen);

            Assert.Equal(UserId, dto.Revenue.AppUserID);
            Assert.Equal(new DateTime(2026, 12, expectedDay), dto.Revenue.EntryDate);
        }

        [Fact]
        public async Task SaveRevenueSetsTheCreatorAndOrg()
        {
            _revenue.AppUserID = "user-2";
            _revenue.OrgID = 8;
            _revenues.Setup(r => r.SaveRevenue(_revenue, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.SaveRevenue(OrgId, _revenue, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal("Item saved", dto.Status);
            Assert.Equal(UserId, _revenue.AppUserID);
            Assert.Equal(OrgId, _revenue.OrgID);
            VerifyCommitted();
        }

        [Fact]
        public async Task GetRevenueReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _revenues.Setup(r => r.GetRevenueAndRelatedFields(RevenueId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((Revenue?)null);

            var dto = await _service.GetRevenueAndRelatedFieldsById(OrgId, RevenueId, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
        }

        [Fact]
        public async Task UpdateRevenueReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _revenues.Setup(r => r.GetRevenue(RevenueId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((Revenue?)null);

            var dto = await _service.UpdateRevenue(OrgId, _revenue, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteRevenueReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _revenues.Setup(r => r.GetRevenue(RevenueId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((Revenue?)null);

            var dto = await _service.DeleteRevenue(OrgId, RevenueId, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task SaveRevenueReportsValidationErrorsWithoutSaving()
        {
            _revenue.ProjectID = 0;

            var dto = await _service.SaveRevenue(OrgId, _revenue, UserId, CancellationToken.None);

            Assert.Equal("Error on save", dto.AppError);
            Assert.Equal("ProjectID", Assert.Single(dto.AppErrorList).Key);
            VerifyNoTransaction();
        }

        [Fact]
        public async Task UpdateRevenueReportsValidationErrorsWithoutSaving()
        {
            _revenue.ProjectID = 0;

            var dto = await _service.UpdateRevenue(OrgId, _revenue, UserId, CancellationToken.None);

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
            var getDto = await _service.GetRevenueAndRelatedFieldsById(OrgId, id, UserId, CancellationToken.None);
            var deleteDto = await _service.DeleteRevenue(OrgId, id, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", getDto.AppError);
            Assert.Equal("Error: Not found", deleteDto.AppError);
            VerifyNoTransaction();
        }

        [Fact]
        public async Task ACancelledRequestIsRolledBackAndRethrown()
        {
            _revenues.Setup(r => r.DeleteRevenue(RevenueId, It.IsAny<CancellationToken>(), null))
                .ThrowsAsync(new OperationCanceledException());

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                _service.DeleteRevenue(OrgId, RevenueId, UserId, new CancellationToken(canceled: true)));

            VerifyRolledBack();
            _logger.VerifyNoOtherCalls();
        }

        private void SetUserNow() =>
            _timeZones.Setup(t => t.ConvertFromUtcToTimeZone(TimeZoneId, It.IsAny<DateTime>()))
                .Returns(new DateTime(2026, 12, 24, 7, 5, 9));

        private void SetFinanceAccess(bool hasAccess) =>
            _unitOfWork.Setup(u => u.UserOrgRoles.HasRoleOrIsAdmin(UserId, OrgId, "finance", It.IsAny<CancellationToken>(), null))
                .ReturnsAsync(hasAccess);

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

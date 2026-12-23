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
        private const string ParentNotFoundMessage = "Error: Project or currency not found";

        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<IRevenuesRepo> _revenues = new();
        private readonly Mock<ILogger<RevenuesService>> _logger = new();
        private readonly InvalidOperationException _exception = new("Database down");
        private readonly Revenue _revenue = new() { ID = RevenueId, AppUserID = UserId, OrgID = OrgId, ProjectID = 5, CurrencyID = 7, Description = "Revenue" };
        private readonly DateTime _date = new(2026, 12, 23);
        private readonly RevenuesService _service;

        public RevenuesServiceTests()
        {
            _unitOfWork.Setup(u => u.Revenues).Returns(_revenues.Object);
            _service = new RevenuesService(Mock.Of<IAppTimeZonesService>(), _unitOfWork.Object, _logger.Object);

            _revenues.Setup(r => r.GetRevenue(RevenueId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(_revenue);
        }

        [Fact]
        public async Task GetRevenuesReportsADatabaseError()
        {
            _revenues.Setup(r => r.GetRevenuesForOrgAndUser(OrgId, UserId, _date, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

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
            // It was still there when the service checked its creator
            _revenues.Setup(r => r.UpdateRevenue(_revenue, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.UpdateRevenue(OrgId, _revenue, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteRevenueReturnsNotFoundWhenTheRevenueHasJustBeenDeleted()
        {
            // It was still there when the service checked its creator
            _revenues.Setup(r => r.DeleteRevenue(RevenueId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.DeleteRevenue(OrgId, RevenueId, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task AnotherUsersRevenueIsReportedAsNotFound()
        {
            _revenue.AppUserID = "user-2";
            _revenues.Setup(r => r.GetRevenueAndRelatedFields(RevenueId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(_revenue);

            var getDto = await _service.GetRevenueAndRelatedFieldsById(OrgId, RevenueId, UserId, CancellationToken.None);
            var updateDto = await _service.UpdateRevenue(OrgId, _revenue, UserId, CancellationToken.None);
            var deleteDto = await _service.DeleteRevenue(OrgId, RevenueId, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", getDto.AppError);
            Assert.Null(getDto.Revenue);
            Assert.Equal("Error: Not found", updateDto.AppError);
            Assert.Equal("Error: Not found", deleteDto.AppError);
            _revenues.Verify(r => r.UpdateRevenue(It.IsAny<Revenue>(), It.IsAny<CancellationToken>(), null), Times.Never);
            _revenues.Verify(r => r.DeleteRevenue(It.IsAny<int>(), It.IsAny<CancellationToken>(), null), Times.Never);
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
        public async Task ACancelledRequestIsRolledBackAndRethrown()
        {
            _revenues.Setup(r => r.DeleteRevenue(RevenueId, It.IsAny<CancellationToken>(), null))
                .ThrowsAsync(new OperationCanceledException());

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                _service.DeleteRevenue(OrgId, RevenueId, UserId, new CancellationToken(canceled: true)));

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

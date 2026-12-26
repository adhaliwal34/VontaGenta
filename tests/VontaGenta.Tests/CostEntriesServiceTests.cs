using System.Data;
using Microsoft.Extensions.Logging;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class CostEntriesServiceTests
    {
        private const int OrgId = 7;
        private const int CostEntryId = 3;
        private const string UserId = "user-1";
        private const string ParentNotFoundMessage = "Error: Project, category or currency not found";

        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<ICostEntriesRepo> _costEntries = new();
        private readonly Mock<ILogger<CostEntriesService>> _logger = new();
        private readonly InvalidOperationException _exception = new("Database down");
        private readonly CostEntry _costEntry = new() { ID = CostEntryId, AppUserID = UserId, OrgID = OrgId, ProjectID = 5, CategoryID = 6, CurrencyID = 7, Name = "Cost entry" };
        private readonly CostEntriesService _service;

        public CostEntriesServiceTests()
        {
            _unitOfWork.Setup(u => u.CostEntries).Returns(_costEntries.Object);
            _service = new CostEntriesService(_unitOfWork.Object, _logger.Object);

            _costEntries.Setup(c => c.GetCostEntry(CostEntryId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(_costEntry);
        }

        [Fact]
        public async Task GetTotalCountReportsADatabaseError()
        {
            _costEntries.Setup(c => c.GetTotalCountCostEntriesForOrg(OrgId, 2026, 12, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.GetTotalCountCostEntriesForOrg(OrgId, 2026, 12, CancellationToken.None);

            Assert.Equal("Error: Getting total count.", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task GetCostEntriesForOrgReportsADatabaseError()
        {
            _costEntries.Setup(c => c.GetCostEntriesForOrg(OrgId, 2026, 12, 1, 20, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.GetCostEntriesForOrg(OrgId, 2026, 12, 1, 20, CancellationToken.None);

            Assert.Equal("Error on getting cost entries", dto.AppError);
            Assert.Empty(dto.List);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task GetCostEntryReportsADatabaseErrorNotNotFound()
        {
            _costEntries.Setup(c => c.GetCostEntryAndRelatedFields(CostEntryId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.GetCostEntryAndRelatedFields(OrgId, CostEntryId, CancellationToken.None);

            Assert.Equal("Error on getting cost entry", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task AnErrorStartingTheTransactionIsHandledToo()
        {
            // The transaction may already be open when setting the active org fails
            _unitOfWork.Setup(u => u.BeginTransactionAsync(OrgId, It.IsAny<IsolationLevel>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(_exception);

            var dto = await _service.SaveCostEntry(OrgId, _costEntry, UserId, CancellationToken.None);

            Assert.Equal("Error on save", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task SaveCostEntryRollsBackWhenTheRepoThrows()
        {
            _costEntries.Setup(c => c.SaveCostEntry(_costEntry, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.SaveCostEntry(OrgId, _costEntry, UserId, CancellationToken.None);

            Assert.Equal("Error on save", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateCostEntryRollsBackWhenTheRepoThrows()
        {
            _costEntries.Setup(c => c.UpdateCostEntry(_costEntry, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.UpdateCostEntry(OrgId, _costEntry, UserId, CancellationToken.None);

            Assert.Equal("Error: Error on update", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteCostEntryRollsBackWhenTheRepoThrows()
        {
            _costEntries.Setup(c => c.DeleteCostEntry(_costEntry, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.DeleteCostEntry(OrgId, CostEntryId, UserId, CancellationToken.None);

            Assert.Equal("Error: Error on delete", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task SaveCostEntryReportsAMissingProjectOrCategory()
        {
            // The repo inserts nothing when the project or category isn't in the active org
            _costEntries.Setup(c => c.SaveCostEntry(_costEntry, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.SaveCostEntry(OrgId, _costEntry, UserId, CancellationToken.None);

            Assert.Equal(ParentNotFoundMessage, dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateCostEntryReturnsNotFoundWhenTheCostEntryHasJustBeenDeleted()
        {
            // It was still there when the service checked its creator
            _costEntries.Setup(c => c.UpdateCostEntry(_costEntry, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.UpdateCostEntry(OrgId, _costEntry, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteCostEntryReturnsNotFoundWhenTheCostEntryHasJustBeenDeleted()
        {
            // It was still there when the service checked its creator
            _costEntries.Setup(c => c.DeleteCostEntry(_costEntry, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.DeleteCostEntry(OrgId, CostEntryId, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task OnlyTheCreatorCanUpdateOrDeleteACostEntry()
        {
            _costEntry.AppUserID = "user-2";

            var updateDto = await _service.UpdateCostEntry(OrgId, _costEntry, UserId, CancellationToken.None);
            var deleteDto = await _service.DeleteCostEntry(OrgId, CostEntryId, UserId, CancellationToken.None);

            Assert.Equal("Error: Action not allowed", updateDto.AppError);
            Assert.Equal("Error: Action not allowed", deleteDto.AppError);
            _costEntries.Verify(c => c.UpdateCostEntry(It.IsAny<CostEntry>(), It.IsAny<CancellationToken>(), null), Times.Never);
            _costEntries.Verify(c => c.DeleteCostEntry(It.IsAny<CostEntry>(), It.IsAny<CancellationToken>(), null), Times.Never);
        }

        [Fact]
        public async Task SaveCostEntryReportsAMissingCurrency()
        {
            var exception = new PostgresException("Database error", "ERROR", "ERROR", PostgresErrorCodes.ForeignKeyViolation);
            _costEntries.Setup(c => c.SaveCostEntry(_costEntry, It.IsAny<CancellationToken>(), null)).ThrowsAsync(exception);

            var dto = await _service.SaveCostEntry(OrgId, _costEntry, UserId, CancellationToken.None);

            Assert.Equal(ParentNotFoundMessage, dto.AppError);
            VerifyLogged(LogLevel.Warning, exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateCostEntryReportsAMissingProjectCategoryOrCurrency()
        {
            var exception = new PostgresException("Database error", "ERROR", "ERROR", PostgresErrorCodes.ForeignKeyViolation);
            _costEntries.Setup(c => c.UpdateCostEntry(_costEntry, It.IsAny<CancellationToken>(), null)).ThrowsAsync(exception);

            var dto = await _service.UpdateCostEntry(OrgId, _costEntry, UserId, CancellationToken.None);

            Assert.Equal(ParentNotFoundMessage, dto.AppError);
            VerifyLogged(LogLevel.Warning, exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task GetTotalCountReturnsTheTotal()
        {
            _costEntries.Setup(r => r.GetTotalCountCostEntriesForOrg(OrgId, 2026, 12, It.IsAny<CancellationToken>(), null)).ReturnsAsync(21);

            var dto = await _service.GetTotalCountCostEntriesForOrg(OrgId, 2026, 12, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal(21, dto.Total);
            VerifyCommitted();
        }

        [Fact]
        public async Task GetCostEntriesForOrgReturnsTheList()
        {
            _costEntries.Setup(r => r.GetCostEntriesForOrg(OrgId, 2026, 12, 2, 20, It.IsAny<CancellationToken>(), null)).ReturnsAsync([_costEntry]);

            var dto = await _service.GetCostEntriesForOrg(OrgId, 2026, 12, 2, 20, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Same(_costEntry, Assert.Single(dto.List));
            VerifyCommitted();
        }

        [Fact]
        public async Task GetCostEntryReturnsTheCostEntry()
        {
            _costEntries.Setup(r => r.GetCostEntryAndRelatedFields(CostEntryId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(_costEntry);

            var dto = await _service.GetCostEntryAndRelatedFields(OrgId, CostEntryId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Same(_costEntry, dto.CostEntry);
            VerifyCommitted();
        }

        [Fact]
        public async Task GetCostEntryReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _costEntries.Setup(r => r.GetCostEntryAndRelatedFields(CostEntryId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((CostEntry?)null);

            var dto = await _service.GetCostEntryAndRelatedFields(OrgId, CostEntryId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
        }

        [Fact]
        public async Task SaveCostEntryCommitsAndReportsTheStatus()
        {
            _costEntries.Setup(r => r.SaveCostEntry(_costEntry, It.IsAny<CancellationToken>(), null)).ReturnsAsync(42);

            var dto = await _service.SaveCostEntry(OrgId, _costEntry, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal("Item saved", dto.Status);
            Assert.Equal(42, dto.SavedID);
            VerifyCommitted();
        }

        [Fact]
        public async Task SaveCostEntryRefusesACostEntryCreatedForAnotherUser()
        {
            _costEntry.AppUserID = "user-2";

            var dto = await _service.SaveCostEntry(OrgId, _costEntry, UserId, CancellationToken.None);

            Assert.Equal("Error: Cannot create cost entries for other users", dto.AppError);
            VerifyNoTransaction();
        }

        [Fact]
        public async Task DeleteCostEntryCommitsAndReportsTheStatus()
        {
            _costEntries.Setup(r => r.DeleteCostEntry(_costEntry, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.DeleteCostEntry(OrgId, CostEntryId, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal("Item deleted", dto.Status);
            VerifyCommitted();
        }

        [Fact]
        public async Task UpdateCostEntryReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _costEntries.Setup(r => r.GetCostEntry(CostEntryId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((CostEntry?)null);

            var dto = await _service.UpdateCostEntry(OrgId, _costEntry, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteCostEntryReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _costEntries.Setup(r => r.GetCostEntry(CostEntryId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((CostEntry?)null);

            var dto = await _service.DeleteCostEntry(OrgId, CostEntryId, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateCostEntryChangesTheStoredRowButNotItsCreatorOrOrg()
        {
            var edited = new CostEntry { ID = CostEntryId, Name = "New name", Amount = 12.5m, AppUserID = "user-2", OrgID = 8 };
            _costEntries.Setup(r => r.UpdateCostEntry(_costEntry, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.UpdateCostEntry(OrgId, edited, UserId, CancellationToken.None);

            Assert.Equal("Item updated", dto.Status);
            Assert.Equal("New name", _costEntry.Name);
            Assert.Equal(12.5m, _costEntry.Amount);
            Assert.Equal(UserId, _costEntry.AppUserID);
            Assert.Equal(OrgId, _costEntry.OrgID);
            VerifyCommitted();
        }

        [Fact]
        public async Task ACancelledRequestIsRolledBackAndRethrown()
        {
            _costEntries.Setup(c => c.DeleteCostEntry(_costEntry, It.IsAny<CancellationToken>(), null))
                .ThrowsAsync(new OperationCanceledException());

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                _service.DeleteCostEntry(OrgId, CostEntryId, UserId, new CancellationToken(canceled: true)));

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

using System.Data;
using Microsoft.Extensions.Logging;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class CostCategoriesServiceTests
    {
        private const int OrgId = 7;
        private const int CategoryId = 3;
        private const string UserId = "user-1";
        private const string BlockedMessage =
            "Failed to delete item. There might be existing data associated to this item which is blocking the deletion.";

        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<ICostCategoriesRepo> _categories = new();
        private readonly Mock<ILogger<CostCategoriesService>> _logger = new();
        private readonly InvalidOperationException _exception = new("Database down");
        private readonly Category _category = new() { ID = CategoryId, AppUserID = UserId, OrgID = OrgId, Name = "Category" };
        private readonly Org _org = new() { ID = OrgId, AdminUserID = UserId };
        private readonly CostCategoriesService _service;

        public CostCategoriesServiceTests()
        {
            _unitOfWork.Setup(u => u.CostCategories).Returns(_categories.Object);
            _service = new CostCategoriesService(_unitOfWork.Object, _logger.Object);

            _categories.Setup(c => c.GetCategory(CategoryId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(_category);
            _unitOfWork.Setup(u => u.Orgs.GetOrg(OrgId, UserId, It.IsAny<CancellationToken>())).ReturnsAsync(_org);
        }

        [Fact]
        public async Task SaveCategoryRefusesAMemberWhoIsNotTheAdmin()
        {
            _org.AdminUserID = "admin-1";

            var dto = await _service.SaveCategory(OrgId, _category, UserId, CancellationToken.None);

            VerifyRefused(dto.AppError);
        }

        // The user created the category, but only the admin can change it
        [Fact]
        public async Task UpdateCategoryRefusesAMemberWhoIsNotTheAdmin()
        {
            _org.AdminUserID = "admin-1";

            var dto = await _service.UpdateCategory(OrgId, _category, UserId, CancellationToken.None);

            VerifyRefused(dto.AppError);
        }

        [Fact]
        public async Task DeleteCategoryRefusesAMemberWhoIsNotTheAdmin()
        {
            _org.AdminUserID = "admin-1";

            var dto = await _service.DeleteCategory(OrgId, CategoryId, UserId, CancellationToken.None);

            VerifyRefused(dto.AppError);
        }

        [Fact]
        public async Task SaveCategoryRefusesAUserWhoHasLeftTheOrg()
        {
            _unitOfWork.Setup(u => u.Orgs.GetOrg(OrgId, UserId, It.IsAny<CancellationToken>())).ReturnsAsync((Org?)null);

            var dto = await _service.SaveCategory(OrgId, _category, UserId, CancellationToken.None);

            VerifyRefused(dto.AppError);
        }

        [Fact]
        public async Task GetCategoriesForOrgReportsADatabaseError()
        {
            _categories.Setup(c => c.GetCategoriesForOrg(OrgId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.GetCategoriesForOrg(OrgId, CancellationToken.None);

            Assert.Equal("Error on getting categories", dto.AppError);
            Assert.Empty(dto.List);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task GetCategoryReportsADatabaseErrorNotNotFound()
        {
            _categories.Setup(c => c.GetCategory(CategoryId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.GetCategory(OrgId, CategoryId, CancellationToken.None);

            Assert.Equal("Error on getting category", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task AnErrorStartingTheTransactionIsHandledToo()
        {
            // The transaction may already be open when setting the active org fails
            _unitOfWork.Setup(u => u.BeginTransactionAsync(OrgId, It.IsAny<IsolationLevel>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(_exception);

            var dto = await _service.SaveCategory(OrgId, _category, UserId, CancellationToken.None);

            Assert.Equal("Error on save", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task SaveCategoryRollsBackWhenTheRepoThrows()
        {
            _categories.Setup(c => c.SaveCategory(_category, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.SaveCategory(OrgId, _category, UserId, CancellationToken.None);

            Assert.Equal("Error on save", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateCategoryRollsBackWhenTheRepoThrows()
        {
            _categories.Setup(c => c.UpdateCategory(_category, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.UpdateCategory(OrgId, _category, UserId, CancellationToken.None);

            Assert.Equal("Error: Error on update", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteCategoryRollsBackWhenTheRepoThrows()
        {
            _categories.Setup(c => c.DeleteCategory(_category, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.DeleteCategory(OrgId, CategoryId, UserId, CancellationToken.None);

            Assert.Equal("Error: Error on delete", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateCategoryReturnsNotFoundWhenTheCategoryHasJustBeenDeleted()
        {
            // It was still there when the service looked it up
            _categories.Setup(c => c.UpdateCategory(_category, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.UpdateCategory(OrgId, _category, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteCategoryReturnsNotFoundWhenTheCategoryHasJustBeenDeleted()
        {
            // It was still there when the service looked it up
            _categories.Setup(c => c.DeleteCategory(_category, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.DeleteCategory(OrgId, CategoryId, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Theory]
        [InlineData(PostgresErrorCodes.RestrictViolation)]
        [InlineData(PostgresErrorCodes.ForeignKeyViolation)]
        public async Task DeleteCategoryExplainsWhenOtherDataBlocksIt(string sqlState)
        {
            var exception = new PostgresException("Database error", "ERROR", "ERROR", sqlState);
            _categories.Setup(c => c.DeleteCategory(_category, It.IsAny<CancellationToken>(), null)).ThrowsAsync(exception);

            var dto = await _service.DeleteCategory(OrgId, CategoryId, UserId, CancellationToken.None);

            Assert.Equal(BlockedMessage, dto.AppError);
            VerifyLogged(LogLevel.Warning, exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task GetCategoriesForOrgReturnsTheList()
        {
            _categories.Setup(r => r.GetCategoriesForOrg(OrgId, It.IsAny<CancellationToken>(), null)).ReturnsAsync([_category]);

            var dto = await _service.GetCategoriesForOrg(OrgId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Same(_category, Assert.Single(dto.List));
            VerifyCommitted();
        }

        [Fact]
        public async Task GetCategoryReturnsTheCategory()
        {
            _categories.Setup(r => r.GetCategory(CategoryId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(_category);

            var dto = await _service.GetCategory(OrgId, CategoryId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Same(_category, dto.Category);
            VerifyCommitted();
        }

        [Fact]
        public async Task GetCategoryReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _categories.Setup(r => r.GetCategory(CategoryId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((Category?)null);

            var dto = await _service.GetCategory(OrgId, CategoryId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
        }

        [Fact]
        public async Task SaveCategoryCommitsAndReportsTheStatus()
        {
            _categories.Setup(r => r.SaveCategory(_category, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.SaveCategory(OrgId, _category, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal("Item saved", dto.Status);
            VerifyCommitted();
        }

        [Fact]
        public async Task SaveCategoryRefusesACategoryCreatedForAnotherUser()
        {
            _category.AppUserID = "user-2";

            var dto = await _service.SaveCategory(OrgId, _category, UserId, CancellationToken.None);

            Assert.Equal("Error: Cannot create categories for other users", dto.AppError);
            VerifyNoTransaction();
        }

        [Fact]
        public async Task DeleteCategoryCommitsAndReportsTheStatus()
        {
            _categories.Setup(r => r.DeleteCategory(_category, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.DeleteCategory(OrgId, CategoryId, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal("Item deleted", dto.Status);
            VerifyCommitted();
        }

        [Fact]
        public async Task UpdateCategoryReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _categories.Setup(r => r.GetCategory(CategoryId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((Category?)null);

            var dto = await _service.UpdateCategory(OrgId, _category, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteCategoryReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _categories.Setup(r => r.GetCategory(CategoryId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((Category?)null);

            var dto = await _service.DeleteCategory(OrgId, CategoryId, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateCategoryChangesTheStoredRowButNotItsCreatorOrOrg()
        {
            var edited = new Category { ID = CategoryId, Name = "New name", AppUserID = "user-2", OrgID = 8 };
            _categories.Setup(r => r.UpdateCategory(_category, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.UpdateCategory(OrgId, edited, UserId, CancellationToken.None);

            Assert.Equal("Item updated", dto.Status);
            Assert.Equal("New name", _category.Name);
            Assert.Equal(UserId, _category.AppUserID);
            Assert.Equal(OrgId, _category.OrgID);
            VerifyCommitted();
        }

        [Fact]
        public async Task SaveCategoryReportsWhenNothingIsInserted()
        {
            _categories.Setup(r => r.SaveCategory(_category, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.SaveCategory(OrgId, _category, UserId, CancellationToken.None);

            Assert.Equal("Save failed", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task ACancelledRequestIsRolledBackAndRethrown()
        {
            _categories.Setup(c => c.DeleteCategory(_category, It.IsAny<CancellationToken>(), null))
                .ThrowsAsync(new OperationCanceledException());

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                _service.DeleteCategory(OrgId, CategoryId, UserId, new CancellationToken(canceled: true)));

            VerifyRolledBack();
            _logger.VerifyNoOtherCalls();
        }

        // The user got the message, and no category was looked up or changed
        private void VerifyRefused(string? error)
        {
            Assert.Equal("Error: Action not allowed", error);
            _categories.VerifyNoOtherCalls();
            VerifyRolledBack();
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

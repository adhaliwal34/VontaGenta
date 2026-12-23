using System.Data;
using Microsoft.Extensions.Logging;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class OrgsServiceTests
    {
        private const int OrgId = 7;
        private const string UserId = "user-1";

        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<ILogger<OrgsService>> _logger = new();
        private readonly InvalidOperationException _exception = new("Database down");
        private readonly Org _org = new() { ID = OrgId, AppUserID = UserId, Name = "Org" };
        private readonly OrgsService _service;

        public OrgsServiceTests()
        {
            _service = new OrgsService(_unitOfWork.Object, _logger.Object);

            _unitOfWork.Setup(u => u.Orgs.GetOrg(OrgId, UserId, It.IsAny<CancellationToken>())).ReturnsAsync(_org);
            _unitOfWork.Setup(u => u.Orgs.GetOrgs(UserId, It.IsAny<CancellationToken>())).ReturnsAsync([_org]);
        }

        [Fact]
        public async Task GetOrgsLetsAnErrorLoadingTheListThrough()
        {
            _unitOfWork.Setup(u => u.Orgs.GetOrgs(UserId, It.IsAny<CancellationToken>())).ThrowsAsync(_exception);

            Assert.Same(_exception, await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _service.GetOrgs(UserId, CancellationToken.None)));
        }

        [Fact]
        public async Task GetOrgsLetsAnErrorLoadingTheActiveOrgThrough()
        {
            _unitOfWork.Setup(u => u.UserOrgs.GetActiveOrg(UserId, It.IsAny<CancellationToken>())).ThrowsAsync(_exception);

            Assert.Same(_exception, await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _service.GetOrgs(UserId, CancellationToken.None)));
        }

        [Fact]
        public async Task GetOrgReportsADatabaseErrorNotNotFound()
        {
            _unitOfWork.Setup(u => u.Orgs.GetOrg(OrgId, UserId, It.IsAny<CancellationToken>())).ThrowsAsync(_exception);

            var dto = await _service.GetOrg(OrgId, UserId, CancellationToken.None);

            Assert.Equal("Error getting the org.", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
        }

        [Fact]
        public async Task GetOrgAndRelatedFieldsReportsADatabaseErrorNotNotFound()
        {
            _unitOfWork.Setup(u => u.Orgs.GetOrgAndRelatedFields(OrgId, UserId, It.IsAny<CancellationToken>())).ThrowsAsync(_exception);

            var dto = await _service.GetOrgAndRelatedFields(OrgId, UserId, CancellationToken.None);

            Assert.Equal("Error getting the org.", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
        }

        [Fact]
        public async Task SaveOrgRollsBackWhenTheRepoThrows()
        {
            _unitOfWork.Setup(u => u.Orgs.SaveOrg(_org, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.SaveOrg(_org, UserId, CancellationToken.None);

            Assert.Equal("Error on save", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateAndDeleteReportAFailedLookupAsAnErrorNotNotFound()
        {
            _unitOfWork.Setup(u => u.Orgs.GetOrg(OrgId, UserId, It.IsAny<CancellationToken>())).ThrowsAsync(_exception);

            var updateDto = await _service.UpdateOrg(_org, UserId, CancellationToken.None);
            var deleteDto = await _service.DeleteOrg(OrgId, UserId, CancellationToken.None);

            Assert.Equal("Error: Error on update", updateDto.AppError);
            Assert.Equal("Error on delete", deleteDto.AppError);
        }

        [Fact]
        public async Task UpdateOrgRollsBackWhenTheRepoThrows()
        {
            _unitOfWork.Setup(u => u.Orgs.UpdateOrg(_org, UserId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.UpdateOrg(_org, UserId, CancellationToken.None);

            Assert.Equal("Error: Error on update", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateOrgReturnsNotFoundForAnOrgTheUserDidNotCreate()
        {
            // The repo only updates orgs the user created
            _unitOfWork.Setup(u => u.Orgs.UpdateOrg(_org, UserId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.UpdateOrg(_org, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Theory]
        [InlineData(PostgresErrorCodes.RestrictViolation)]
        [InlineData(PostgresErrorCodes.ForeignKeyViolation)]
        public async Task DeleteOrgExplainsWhenOtherDataBlocksIt(string sqlState)
        {
            var exception = new PostgresException("Database error", "ERROR", "ERROR", sqlState);
            _unitOfWork.Setup(u => u.Orgs.DeleteOrg(_org, UserId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(exception);

            var dto = await _service.DeleteOrg(OrgId, UserId, CancellationToken.None);

            Assert.Equal("Failed to delete the org. Existing data or unanswered invites might be blocking the deletion.", dto.AppError);
            VerifyLogged(LogLevel.Warning, exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteOrgRollsBackWhenTheRepoThrows()
        {
            _unitOfWork.Setup(u => u.Orgs.DeleteOrg(_org, UserId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.DeleteOrg(OrgId, UserId, CancellationToken.None);

            Assert.Equal("Error on delete", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task ACancelledWriteIsRolledBackAndRethrown()
        {
            _unitOfWork.Setup(u => u.Orgs.DeleteOrg(_org, UserId, It.IsAny<CancellationToken>(), null))
                .ThrowsAsync(new OperationCanceledException());

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                _service.DeleteOrg(OrgId, UserId, new CancellationToken(canceled: true)));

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
            _unitOfWork.Verify(u => u.BeginTransactionAsync(It.IsAny<IsolationLevel>(), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(u => u.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWork.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}

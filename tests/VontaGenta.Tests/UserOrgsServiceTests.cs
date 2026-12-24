using System.Data;
using Microsoft.Extensions.Logging;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class UserOrgsServiceTests
    {
        private const int OrgId = 7;
        private const string UserId = "user-1";

        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<ILogger<UserOrgsService>> _logger = new();
        private readonly InvalidOperationException _exception = new("Database down");
        private readonly UserOrgsService _service;

        public UserOrgsServiceTests()
        {
            _service = new UserOrgsService(_unitOfWork.Object, _logger.Object);

            _unitOfWork.Setup(u => u.Orgs.GetOrg(OrgId, UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Org { ID = OrgId, AdminUserID = "admin-1" });
        }

        [Fact]
        public async Task GetActiveOrgLetsADatabaseErrorThrough()
        {
            _unitOfWork.Setup(u => u.UserOrgs.GetActiveOrg(UserId, It.IsAny<CancellationToken>())).ThrowsAsync(_exception);

            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _service.GetActiveOrg(UserId, CancellationToken.None));

            Assert.Same(_exception, thrown);
        }

        [Fact]
        public async Task GetActiveOrgReturnsAnErrorWhenTheUserHasNoActiveOrg()
        {
            _unitOfWork.Setup(u => u.UserOrgs.GetActiveOrg(UserId, It.IsAny<CancellationToken>())).ReturnsAsync((Org?)null);

            var dto = await _service.GetActiveOrg(UserId, CancellationToken.None);

            Assert.Equal("Active org not found", dto.AppError);
        }

        [Fact]
        public async Task GetUsersInOrgLogsAndReturnsAnErrorWhenTheRepoThrows()
        {
            _unitOfWork.Setup(u => u.UserOrgs.GetUsersInOrg(OrgId, It.IsAny<CancellationToken>())).ThrowsAsync(_exception);

            var dto = await _service.GetUsersInOrg(OrgId, CancellationToken.None);

            Assert.Equal("Error getting the members of the org.", dto.AppError);
            VerifyErrorLogged();
        }

        [Fact]
        public async Task LeaveOrgReportsAFailedLookupAsAnErrorNotAsNotFound()
        {
            _unitOfWork.Setup(u => u.Orgs.GetOrg(OrgId, UserId, It.IsAny<CancellationToken>())).ThrowsAsync(_exception);

            var dto = await _service.LeaveOrg(UserId, OrgId, CancellationToken.None);

            Assert.Equal("Error on leaving org", dto.AppError);
            VerifyErrorLogged();
        }

        [Fact]
        public async Task LeaveOrgRollsBackWhenTheRepoThrows()
        {
            _unitOfWork.Setup(u => u.UserOrgs.LeaveOrg(UserId, OrgId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.LeaveOrg(UserId, OrgId, CancellationToken.None);

            Assert.Equal("Error on leaving org", dto.AppError);
            VerifyErrorLogged();
            VerifyRolledBack();
        }

        [Fact]
        public async Task LeaveOrgReturnsNotFoundWhenTheUserHasAlreadyLeft()
        {
            _unitOfWork.Setup(u => u.UserOrgs.LeaveOrg(UserId, OrgId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.LeaveOrg(UserId, OrgId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task LeaveOrgRefusesTheAdmin()
        {
            _unitOfWork.Setup(u => u.Orgs.GetOrg(OrgId, UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Org { ID = OrgId, AdminUserID = UserId });

            var dto = await _service.LeaveOrg(UserId, OrgId, CancellationToken.None);

            Assert.Equal(LeaveOrgDTO.AdminCannotLeave, dto.AppError);
            _unitOfWork.Verify(u => u.UserOrgs.LeaveOrg(UserId, OrgId, It.IsAny<CancellationToken>(), null), Times.Never);
        }

        [Fact]
        public async Task LeaveOrgRefusesAUserMadeTheAdminMeanwhile()
        {
            // The database checks that the admin is a member when the transaction commits
            var exception = new PostgresException("Database error", "ERROR", "ERROR", PostgresErrorCodes.ForeignKeyViolation);
            _unitOfWork.Setup(u => u.UserOrgs.LeaveOrg(UserId, OrgId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);
            _unitOfWork.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>())).ThrowsAsync(exception);

            var dto = await _service.LeaveOrg(UserId, OrgId, CancellationToken.None);

            Assert.Equal(LeaveOrgDTO.AdminCannotLeave, dto.AppError);
            Assert.Null(dto.Status);
            _logger.Verify(l => l.Log(LogLevel.Warning, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), exception,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
            _logger.VerifyNoOtherCalls();
            _unitOfWork.Verify(u => u.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task SetActiveOrgRollsBackWhenTheRepoThrows()
        {
            _unitOfWork.Setup(u => u.UserOrgs.SetActiveOrg(UserId, OrgId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.SetActiveOrg(UserId, OrgId, CancellationToken.None);

            Assert.Equal("Error on setting active org", dto.AppError);
            VerifyErrorLogged();
            VerifyRolledBack();
        }

        [Fact]
        public async Task ACancelledWriteIsRolledBackAndRethrown()
        {
            _unitOfWork.Setup(u => u.UserOrgs.SetActiveOrg(UserId, OrgId, It.IsAny<CancellationToken>(), null))
                .ThrowsAsync(new OperationCanceledException());

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                _service.SetActiveOrg(UserId, OrgId, new CancellationToken(canceled: true)));

            VerifyRolledBack();
            _logger.VerifyNoOtherCalls();
        }

        // The exception was logged once as an error, and nothing else was logged
        private void VerifyErrorLogged()
        {
            _logger.Verify(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), _exception,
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

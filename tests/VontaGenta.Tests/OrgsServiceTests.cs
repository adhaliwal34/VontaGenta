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
        private const string NewAdminId = "user-2";
        private const string MemberId = "user-3";

        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<ILogger<OrgsService>> _logger = new();
        private readonly InvalidOperationException _exception = new("Database down");
        private readonly Org _org = new() { ID = OrgId, AppUserID = UserId, AdminUserID = UserId, Name = "Org" };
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
        public async Task GetOrgAndRelatedFieldsReportsADatabaseErrorNotNotFound()
        {
            _unitOfWork.Setup(u => u.Orgs.GetOrgAndRelatedFields(OrgId, UserId, It.IsAny<CancellationToken>())).ThrowsAsync(_exception);

            var dto = await _service.GetOrgAndRelatedFields(OrgId, UserId, CancellationToken.None);

            Assert.Equal("Error getting the org.", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
        }

        [Fact]
        public async Task GetOrgAsAdminReturnsTheOrgToItsAdmin()
        {
            _unitOfWork.Setup(u => u.Orgs.GetOrgAndRelatedFields(OrgId, UserId, It.IsAny<CancellationToken>())).ReturnsAsync(_org);

            var dto = await _service.GetOrgAsAdmin(OrgId, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Same(_org, dto.Org);
        }

        [Fact]
        public async Task GetOrgAsAdminReturnsNotFoundForAnOrgTheUserIsNotIn()
        {
            _unitOfWork.Setup(u => u.Orgs.GetOrgAndRelatedFields(OrgId, UserId, It.IsAny<CancellationToken>())).ReturnsAsync((Org?)null);

            var dto = await _service.GetOrgAsAdmin(OrgId, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
        }

        [Fact]
        public async Task TheCreatorIsRefusedWhenSomeoneElseIsTheAdmin()
        {
            _org.AdminUserID = "admin-1";
            _unitOfWork.Setup(u => u.Orgs.GetOrgAndRelatedFields(OrgId, UserId, It.IsAny<CancellationToken>())).ReturnsAsync(_org);

            var getDto = await _service.GetOrgAsAdmin(OrgId, UserId, CancellationToken.None);
            var updateDto = await _service.UpdateOrg(_org, UserId, CancellationToken.None);
            var deleteDto = await _service.DeleteOrg(OrgId, UserId, CancellationToken.None);

            Assert.All([getDto.AppError, updateDto.AppError, deleteDto.AppError],
                error => Assert.Equal("Error: Action not allowed", error));
            _unitOfWork.Verify(u => u.BeginTransactionAsync(It.IsAny<IsolationLevel>(), It.IsAny<CancellationToken>()), Times.Never);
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
        public async Task UpdateOrgRollsBackWhenTheUserStoppedBeingTheAdminMeanwhile()
        {
            // The repo only updates orgs the user is the admin of
            _unitOfWork.Setup(u => u.Orgs.UpdateOrg(_org, UserId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.UpdateOrg(_org, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task ChangeAdminCommitsWhenTheAdminHandsOver()
        {
            _unitOfWork.Setup(u => u.Orgs.ChangeAdmin(OrgId, NewAdminId, UserId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.ChangeAdmin(OrgId, NewAdminId, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal("Admin changed", dto.Status);
            _unitOfWork.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Theory]
        [InlineData("admin-1", NewAdminId, "Error: Action not allowed")]
        [InlineData(UserId, UserId, "Error: You are already the admin of this org.")]
        public async Task ChangeAdminIsRefusedBeforeItStarts(string currentAdminId, string newAdminId, string error)
        {
            _org.AdminUserID = currentAdminId;

            var dto = await _service.ChangeAdmin(OrgId, newAdminId, UserId, CancellationToken.None);

            Assert.Equal(error, dto.AppError);
            _unitOfWork.Verify(u => u.BeginTransactionAsync(It.IsAny<IsolationLevel>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ChangeAdminRollsBackWhenTheUserStoppedBeingTheAdminMeanwhile()
        {
            _unitOfWork.Setup(u => u.Orgs.ChangeAdmin(OrgId, NewAdminId, UserId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.ChangeAdmin(OrgId, NewAdminId, UserId, CancellationToken.None);

            Assert.Equal("Error: Action not allowed", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task ChangeAdminExplainsWhenTheNewAdminIsNotAMember()
        {
            // The database checks membership when the transaction commits
            var exception = new PostgresException("Database error", "ERROR", "ERROR", PostgresErrorCodes.ForeignKeyViolation);
            _unitOfWork.Setup(u => u.Orgs.ChangeAdmin(OrgId, NewAdminId, UserId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);
            _unitOfWork.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>())).ThrowsAsync(exception);

            var dto = await _service.ChangeAdmin(OrgId, NewAdminId, UserId, CancellationToken.None);

            Assert.Equal("Error: The new admin must be a member of the org.", dto.AppError);
            Assert.Null(dto.Status);
            VerifyLogged(LogLevel.Warning, exception);
        }

        [Fact]
        public async Task ChangeAdminRollsBackWhenTheRepoThrows()
        {
            _unitOfWork.Setup(u => u.Orgs.ChangeAdmin(OrgId, NewAdminId, UserId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.ChangeAdmin(OrgId, NewAdminId, UserId, CancellationToken.None);

            Assert.Equal("Error changing the admin", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task GetFinanceMembersReturnsTheMembersAndWhoHasTheRole()
        {
            List<UserOrg> members = [new() { AppUserID = UserId }, new() { AppUserID = MemberId }];
            _unitOfWork.Setup(u => u.UserOrgs.GetUsersInOrg(OrgId, It.IsAny<CancellationToken>())).ReturnsAsync(members);
            _unitOfWork.Setup(u => u.UserOrgRoles.GetUserIdsWithRole(OrgId, "finance", It.IsAny<CancellationToken>(), null)).ReturnsAsync([MemberId]);

            var dto = await _service.GetFinanceMembers(OrgId, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Same(_org, dto.Org);
            Assert.Equal(members, dto.Members);
            Assert.Equal([MemberId], dto.FinanceUserIds);
        }

        [Fact]
        public async Task GetFinanceMembersReportsADatabaseError()
        {
            _unitOfWork.Setup(u => u.UserOrgs.GetUsersInOrg(OrgId, It.IsAny<CancellationToken>())).ThrowsAsync(_exception);

            var dto = await _service.GetFinanceMembers(OrgId, UserId, CancellationToken.None);

            Assert.Equal("Error getting the finance members.", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
        }

        [Fact]
        public async Task OnlyTheAdminCanSeeOrChangeTheFinanceMembers()
        {
            _org.AdminUserID = "admin-1";

            var getDto = await _service.GetFinanceMembers(OrgId, UserId, CancellationToken.None);
            var addDto = await _service.SetFinanceRole(OrgId, UserId, true, UserId, CancellationToken.None);
            var removeDto = await _service.SetFinanceRole(OrgId, MemberId, false, UserId, CancellationToken.None);

            Assert.All([getDto.AppError, addDto.AppError, removeDto.AppError],
                error => Assert.Equal("Error: Action not allowed", error));
            Assert.Empty(getDto.Members);
            _unitOfWork.Verify(u => u.BeginTransactionAsync(It.IsAny<IsolationLevel>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task FinanceMembersAreNotFoundForAnOrgTheUserIsNotIn()
        {
            _unitOfWork.Setup(u => u.Orgs.GetOrg(OrgId, UserId, It.IsAny<CancellationToken>())).ReturnsAsync((Org?)null);

            var getDto = await _service.GetFinanceMembers(OrgId, UserId, CancellationToken.None);
            var setDto = await _service.SetFinanceRole(OrgId, MemberId, true, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", getDto.AppError);
            Assert.Equal("Error: Not found", setDto.AppError);
        }

        [Theory]
        [InlineData(true, 1, "Finance member added")]
        [InlineData(true, 0, "Finance member added")]
        [InlineData(false, 1, "Finance member removed")]
        [InlineData(false, 0, "Finance member removed")]
        public async Task SetFinanceRoleSucceedsEvenIfNothingNeededToChange(bool hasRole, int affectedRows, string status)
        {
            _unitOfWork.Setup(u => u.UserOrgRoles.AddRole(MemberId, OrgId, "finance", It.IsAny<CancellationToken>(), null)).ReturnsAsync(affectedRows);
            _unitOfWork.Setup(u => u.UserOrgRoles.RemoveRole(MemberId, OrgId, "finance", It.IsAny<CancellationToken>(), null)).ReturnsAsync(affectedRows);

            var dto = await _service.SetFinanceRole(OrgId, MemberId, hasRole, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal(status, dto.Status);
            _unitOfWork.Verify(u => u.UserOrgRoles.AddRole(MemberId, OrgId, "finance", It.IsAny<CancellationToken>(), null), Times.Exactly(hasRole ? 1 : 0));
            _unitOfWork.Verify(u => u.UserOrgRoles.RemoveRole(MemberId, OrgId, "finance", It.IsAny<CancellationToken>(), null), Times.Exactly(hasRole ? 0 : 1));
            _unitOfWork.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task SetFinanceRoleExplainsWhenTheUserIsNotAMember()
        {
            var exception = new PostgresException("Database error", "ERROR", "ERROR", PostgresErrorCodes.ForeignKeyViolation);
            _unitOfWork.Setup(u => u.UserOrgRoles.AddRole(MemberId, OrgId, "finance", It.IsAny<CancellationToken>(), null)).ThrowsAsync(exception);

            var dto = await _service.SetFinanceRole(OrgId, MemberId, true, UserId, CancellationToken.None);

            Assert.Equal("Error: Only members of the org can have the finance role.", dto.AppError);
            VerifyLogged(LogLevel.Warning, exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task SetFinanceRoleRollsBackWhenTheRepoThrows()
        {
            _unitOfWork.Setup(u => u.UserOrgRoles.RemoveRole(MemberId, OrgId, "finance", It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.SetFinanceRole(OrgId, MemberId, false, UserId, CancellationToken.None);

            Assert.Equal("Error changing the finance members", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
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

            Assert.Equal("Failed to delete the org. Existing data might be blocking the deletion.", dto.AppError);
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

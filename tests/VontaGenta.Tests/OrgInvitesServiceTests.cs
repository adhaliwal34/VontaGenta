using System.Data;
using Microsoft.Extensions.Logging;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class OrgInvitesServiceTests
    {
        private const int OrgId = 7;
        private const int InviteId = 3;
        private const string UserId = "user-1";
        private const string InvitedUserId = "user-2";
        private const string InvitedEmail = "invited@example.com";

        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<ILogger<OrgInvitesService>> _logger = new();
        private readonly OrgInvitesService _service;

        public OrgInvitesServiceTests()
        {
            _service = new OrgInvitesService(_unitOfWork.Object, _logger.Object);

            // An invite to accept or ignore
            _unitOfWork.Setup(u => u.OrgInvites.GetOrgInvite(InviteId, UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new OrgInvite { ID = InviteId, OrgID = OrgId, ToUserID = UserId });

            // An org with no invites or other members, and a user who can be invited to it
            _unitOfWork.Setup(u => u.Orgs.GetOrg(OrgId, UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Org { ID = OrgId, AdminUserID = UserId });
            _unitOfWork.Setup(u => u.OrgInvites.GetOrgInvites(OrgId, UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync([]);
            _unitOfWork.Setup(u => u.UserOrgs.GetUsersInOrg(OrgId, It.IsAny<CancellationToken>()))
                .ReturnsAsync([]);
            _unitOfWork.Setup(u => u.ApplicationUsers.GetUserIdsByEmails(new[] { InvitedEmail }, It.IsAny<CancellationToken>()))
                .ReturnsAsync([InvitedUserId]);
        }

        [Fact]
        public async Task GetAllInvitesToUserLogsAndReturnsAnErrorWhenTheRepoThrows()
        {
            var exception = new InvalidOperationException("Database down");
            _unitOfWork.Setup(u => u.OrgInvites.GetAllInvitesToUser(UserId, It.IsAny<CancellationToken>()))
                .ThrowsAsync(exception);

            var dto = await _service.GetAllInvitesToUser(UserId, CancellationToken.None);

            Assert.False(dto.IsSuccess);
            Assert.Equal("Error getting invites to orgs.", dto.AppError);
            VerifyLogged(LogLevel.Error, exception);
        }

        [Fact]
        public async Task ACancelledReadIsRethrownAndNotLogged()
        {
            _unitOfWork.Setup(u => u.OrgInvites.GetAllInvitesToUser(UserId, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new OperationCanceledException());

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                _service.GetAllInvitesToUser(UserId, new CancellationToken(canceled: true)));

            _logger.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ACancelledWriteIsRolledBackAndRethrown()
        {
            _unitOfWork.Setup(u => u.OrgInvites.AcceptOrgInvite(It.IsAny<OrgInvite>(), UserId, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new OperationCanceledException());

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                _service.AcceptOrgInvite(InviteId, UserId, new CancellationToken(canceled: true)));

            VerifyRolledBack();
            _logger.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task GetOrgInviteToUserLogsAndReturnsAnErrorWhenTheRepoThrows()
        {
            var exception = new InvalidOperationException("Database down");
            _unitOfWork.Setup(u => u.OrgInvites.GetOrgInvite(InviteId, UserId, It.IsAny<CancellationToken>()))
                .ThrowsAsync(exception);

            var dto = await _service.GetOrgInviteToUser(InviteId, UserId, CancellationToken.None);

            // Not "Invite not found", which is for an invite that doesn't exist
            Assert.Equal("Error getting invites to orgs.", dto.AppError);
            VerifyLogged(LogLevel.Error, exception);
        }

        [Fact]
        public async Task AddOrgInvitesLogsAndReturnsAnErrorWhenLoadingExistingInvitesThrows()
        {
            var exception = new InvalidOperationException("Database down");
            _unitOfWork.Setup(u => u.OrgInvites.GetOrgInvites(OrgId, UserId, It.IsAny<CancellationToken>()))
                .ThrowsAsync(exception);

            var dto = await _service.AddOrgInvites(OrgId, UserId, InvitedEmail, CancellationToken.None);

            Assert.Equal("Error sending invites.", dto.AppError);
            VerifyLogged(LogLevel.Error, exception);
        }

        [Fact]
        public async Task AddOrgInvitesLogsAndReturnsAnErrorWhenLoadingMembersThrows()
        {
            var exception = new InvalidOperationException("Database down");
            _unitOfWork.Setup(u => u.UserOrgs.GetUsersInOrg(OrgId, It.IsAny<CancellationToken>()))
                .ThrowsAsync(exception);

            var dto = await _service.AddOrgInvites(OrgId, UserId, InvitedEmail, CancellationToken.None);

            Assert.Equal("Error sending invites.", dto.AppError);
            VerifyLogged(LogLevel.Error, exception);
        }

        [Fact]
        public async Task AddOrgInvitesRefusesAMemberWhoIsNotTheAdmin()
        {
            _unitOfWork.Setup(u => u.Orgs.GetOrg(OrgId, UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Org { ID = OrgId, AppUserID = UserId, AdminUserID = "admin-1" });

            var dto = await _service.AddOrgInvites(OrgId, UserId, InvitedEmail, CancellationToken.None);

            Assert.Equal("Error: Action not allowed", dto.AppError);
            _unitOfWork.Verify(u => u.OrgInvites.SaveOrgInvites(It.IsAny<List<OrgInvite>>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task AddOrgInvitesOnlyInvitesPeopleWhoAreNotMembersOrAlreadyInvited()
        {
            _unitOfWork.Setup(u => u.UserOrgs.GetUsersInOrg(OrgId, It.IsAny<CancellationToken>()))
                .ReturnsAsync([new UserOrg { AppUserID = "member" }]);
            _unitOfWork.Setup(u => u.OrgInvites.GetOrgInvites(OrgId, UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync([new OrgInvite { ToUserID = "already-invited" }]);
            _unitOfWork.Setup(u => u.ApplicationUsers.GetUserIdsByEmails(new[] { "a@example.com", " b@example.com" }, It.IsAny<CancellationToken>()))
                .ReturnsAsync(["member", "already-invited", InvitedUserId]);
            List<OrgInvite> saved = [];
            _unitOfWork.Setup(u => u.OrgInvites.SaveOrgInvites(It.IsAny<List<OrgInvite>>(), It.IsAny<CancellationToken>()))
                .Callback((List<OrgInvite> invites, CancellationToken _) => saved = invites)
                .ReturnsAsync(1);

            var dto = await _service.AddOrgInvites(OrgId, UserId, "a@example.com, b@example.com", CancellationToken.None);

            Assert.True(dto.IsSuccess);
            var invite = Assert.Single(saved);
            Assert.Equal((OrgId, InvitedUserId), (invite.OrgID, invite.ToUserID));
        }

        [Fact]
        public async Task AddOrgInvitesLogsAndReturnsAnErrorWhenLookingUpTheEmailsThrows()
        {
            var exception = new InvalidOperationException("Database down");
            _unitOfWork.Setup(u => u.ApplicationUsers.GetUserIdsByEmails(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(exception);

            var dto = await _service.AddOrgInvites(OrgId, UserId, InvitedEmail, CancellationToken.None);

            Assert.Equal("Error sending invites.", dto.AppError);
            VerifyLogged(LogLevel.Error, exception);
        }

        [Theory]
        [InlineData(PostgresErrorCodes.UniqueViolation, LogLevel.Warning, "Someone on the list has just been invited. Please try again.")]
        [InlineData(PostgresErrorCodes.ForeignKeyViolation, LogLevel.Error, "Error sending invites.")]
        public async Task AddOrgInvitesRollsBackWhenSavingThrows(string sqlState, LogLevel level, string error)
        {
            var exception = DatabaseError(sqlState);
            _unitOfWork.Setup(u => u.OrgInvites.SaveOrgInvites(It.IsAny<List<OrgInvite>>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(exception);

            var dto = await _service.AddOrgInvites(OrgId, UserId, InvitedEmail, CancellationToken.None);

            Assert.Equal(error, dto.AppError);
            VerifyLogged(level, exception);
            VerifyRolledBack();
        }

        [Theory]
        [InlineData(PostgresErrorCodes.UniqueViolation, LogLevel.Warning, "You are already a member of this org.")]
        [InlineData(PostgresErrorCodes.ForeignKeyViolation, LogLevel.Error, "Error accepting invite to org.")]
        public async Task AcceptOrgInviteRollsBackWhenTheRepoThrows(string sqlState, LogLevel level, string error)
        {
            var exception = DatabaseError(sqlState);
            _unitOfWork.Setup(u => u.OrgInvites.AcceptOrgInvite(It.IsAny<OrgInvite>(), UserId, It.IsAny<CancellationToken>()))
                .ThrowsAsync(exception);

            var dto = await _service.AcceptOrgInvite(InviteId, UserId, CancellationToken.None);

            Assert.Equal(error, dto.AppError);
            VerifyLogged(level, exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteOrgInviteRollsBackWhenTheRepoThrows()
        {
            var exception = new InvalidOperationException("Database down");
            _unitOfWork.Setup(u => u.OrgInvites.DeleteOrgInvite(It.IsAny<OrgInvite>(), UserId, It.IsAny<CancellationToken>()))
                .ThrowsAsync(exception);

            var dto = await _service.DeleteOrgInvite(InviteId, UserId, CancellationToken.None);

            Assert.Equal("Error ignoring invite to org.", dto.AppError);
            VerifyLogged(LogLevel.Error, exception);
            VerifyRolledBack();
        }

        private static PostgresException DatabaseError(string sqlState) =>
            new("Database error", "ERROR", "ERROR", sqlState);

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

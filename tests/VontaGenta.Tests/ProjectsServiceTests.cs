using System.Data;
using Microsoft.Extensions.Logging;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class ProjectsServiceTests
    {
        private const int OrgId = 7;
        private const int ProjectId = 3;
        private const string UserId = "user-1";
        private const string BlockedMessage =
            "Failed to delete item. There might be existing data associated to this item which is blocking the deletion.";

        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<IProjectsRepo> _projects = new();
        private readonly Mock<ILogger<ProjectsService>> _logger = new();
        private readonly InvalidOperationException _exception = new("Database down");
        private readonly Project _project = new() { ID = ProjectId, AppUserID = UserId, OrgID = OrgId, ClientID = 5, Name = "Project" };
        private readonly ProjectsService _service;

        public ProjectsServiceTests()
        {
            _unitOfWork.Setup(u => u.Projects).Returns(_projects.Object);
            _service = new ProjectsService(_unitOfWork.Object, _logger.Object);

            _projects.Setup(p => p.GetProject(ProjectId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(_project);
        }

        [Fact]
        public async Task GetProjectsForOrgReportsADatabaseError()
        {
            _projects.Setup(p => p.GetProjectsForOrg(OrgId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.GetProjectsForOrg(OrgId, CancellationToken.None);

            Assert.Equal("Error on getting projects", dto.AppError);
            Assert.Empty(dto.List);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task GetProjectReportsADatabaseErrorNotNotFound()
        {
            _projects.Setup(p => p.GetProjectAndRelatedFields(ProjectId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.GetProjectAndRelatedFields(OrgId, ProjectId, CancellationToken.None);

            Assert.Equal("Error on getting project", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task AnErrorStartingTheTransactionIsHandledToo()
        {
            // The transaction may already be open when setting the active org fails
            _unitOfWork.Setup(u => u.BeginTransactionAsync(OrgId, It.IsAny<IsolationLevel>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(_exception);

            var dto = await _service.SaveProject(OrgId, _project, UserId, CancellationToken.None);

            Assert.Equal("Error on save", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task SaveProjectRollsBackWhenTheRepoThrows()
        {
            _projects.Setup(p => p.SaveProject(_project, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.SaveProject(OrgId, _project, UserId, CancellationToken.None);

            Assert.Equal("Error on save", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateProjectRollsBackWhenTheRepoThrows()
        {
            _projects.Setup(p => p.UpdateProject(_project, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.UpdateProject(OrgId, _project, UserId, CancellationToken.None);

            Assert.Equal("Error: Error on update", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteProjectRollsBackWhenTheRepoThrows()
        {
            _projects.Setup(p => p.DeleteProject(_project, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.DeleteProject(OrgId, ProjectId, UserId, CancellationToken.None);

            Assert.Equal("Error: Error on delete", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task SaveProjectReportsAMissingClient()
        {
            // The repo inserts nothing when the client isn't in the active org
            _projects.Setup(p => p.SaveProject(_project, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.SaveProject(OrgId, _project, UserId, CancellationToken.None);

            Assert.Equal("Error: Client not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateProjectReturnsNotFoundWhenTheProjectHasJustBeenDeleted()
        {
            // It was still there when the service checked its creator
            _projects.Setup(p => p.UpdateProject(_project, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.UpdateProject(OrgId, _project, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteProjectReturnsNotFoundWhenTheProjectHasJustBeenDeleted()
        {
            // It was still there when the service checked its creator
            _projects.Setup(p => p.DeleteProject(_project, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.DeleteProject(OrgId, ProjectId, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task OnlyTheCreatorCanUpdateOrDeleteAProject()
        {
            _project.AppUserID = "user-2";

            var updateDto = await _service.UpdateProject(OrgId, _project, UserId, CancellationToken.None);
            var deleteDto = await _service.DeleteProject(OrgId, ProjectId, UserId, CancellationToken.None);

            Assert.Equal("Error: action not allowed", updateDto.AppError);
            Assert.Equal("Error: action not allowed", deleteDto.AppError);
            _projects.Verify(p => p.UpdateProject(It.IsAny<Project>(), It.IsAny<CancellationToken>(), null), Times.Never);
            _projects.Verify(p => p.DeleteProject(It.IsAny<Project>(), It.IsAny<CancellationToken>(), null), Times.Never);
        }

        [Fact]
        public async Task UpdateProjectReportsAMissingClient()
        {
            var exception = new PostgresException("Database error", "ERROR", "ERROR", PostgresErrorCodes.ForeignKeyViolation);
            _projects.Setup(p => p.UpdateProject(_project, It.IsAny<CancellationToken>(), null)).ThrowsAsync(exception);

            var dto = await _service.UpdateProject(OrgId, _project, UserId, CancellationToken.None);

            Assert.Equal("Error: Client not found", dto.AppError);
            VerifyLogged(LogLevel.Warning, exception);
            VerifyRolledBack();
        }

        [Theory]
        [InlineData(PostgresErrorCodes.RestrictViolation)]
        [InlineData(PostgresErrorCodes.ForeignKeyViolation)]
        public async Task DeleteProjectExplainsWhenOtherDataBlocksIt(string sqlState)
        {
            var exception = new PostgresException("Database error", "ERROR", "ERROR", sqlState);
            _projects.Setup(p => p.DeleteProject(_project, It.IsAny<CancellationToken>(), null)).ThrowsAsync(exception);

            var dto = await _service.DeleteProject(OrgId, ProjectId, UserId, CancellationToken.None);

            Assert.Equal(BlockedMessage, dto.AppError);
            VerifyLogged(LogLevel.Warning, exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task GetProjectsForOrgReturnsTheList()
        {
            _projects.Setup(r => r.GetProjectsForOrg(OrgId, It.IsAny<CancellationToken>(), null)).ReturnsAsync([_project]);

            var dto = await _service.GetProjectsForOrg(OrgId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Same(_project, Assert.Single(dto.List));
            VerifyCommitted();
        }

        [Fact]
        public async Task GetProjectReturnsTheProject()
        {
            _projects.Setup(r => r.GetProjectAndRelatedFields(ProjectId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(_project);

            var dto = await _service.GetProjectAndRelatedFields(OrgId, ProjectId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Same(_project, dto.Project);
            VerifyCommitted();
        }

        [Fact]
        public async Task GetProjectReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _projects.Setup(r => r.GetProjectAndRelatedFields(ProjectId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((Project?)null);

            var dto = await _service.GetProjectAndRelatedFields(OrgId, ProjectId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
        }

        [Fact]
        public async Task SaveProjectCommitsAndReportsTheStatus()
        {
            _projects.Setup(r => r.SaveProject(_project, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.SaveProject(OrgId, _project, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal("Item saved", dto.Status);
            VerifyCommitted();
        }

        [Fact]
        public async Task SaveProjectRefusesAProjectCreatedForAnotherUser()
        {
            _project.AppUserID = "user-2";

            var dto = await _service.SaveProject(OrgId, _project, UserId, CancellationToken.None);

            Assert.Equal("Error: Cannot create projects for other users", dto.AppError);
            VerifyNoTransaction();
        }

        [Fact]
        public async Task DeleteProjectCommitsAndReportsTheStatus()
        {
            _projects.Setup(r => r.DeleteProject(_project, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.DeleteProject(OrgId, ProjectId, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal("Item deleted", dto.Status);
            VerifyCommitted();
        }

        [Fact]
        public async Task UpdateProjectReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _projects.Setup(r => r.GetProject(ProjectId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((Project?)null);

            var dto = await _service.UpdateProject(OrgId, _project, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteProjectReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _projects.Setup(r => r.GetProject(ProjectId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((Project?)null);

            var dto = await _service.DeleteProject(OrgId, ProjectId, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateProjectChangesTheStoredRowButNotItsCreatorOrOrg()
        {
            var edited = new Project { ID = ProjectId, Name = "New name", ClientID = 6, AppUserID = "user-2", OrgID = 8 };
            _projects.Setup(r => r.UpdateProject(_project, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.UpdateProject(OrgId, edited, UserId, CancellationToken.None);

            Assert.Equal("Item updated", dto.Status);
            Assert.Equal("New name", _project.Name);
            Assert.Equal(6, _project.ClientID);
            Assert.Equal(UserId, _project.AppUserID);
            Assert.Equal(OrgId, _project.OrgID);
            VerifyCommitted();
        }

        [Fact]
        public async Task ACancelledRequestIsRolledBackAndRethrown()
        {
            _projects.Setup(p => p.DeleteProject(_project, It.IsAny<CancellationToken>(), null))
                .ThrowsAsync(new OperationCanceledException());

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                _service.DeleteProject(OrgId, ProjectId, UserId, new CancellationToken(canceled: true)));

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

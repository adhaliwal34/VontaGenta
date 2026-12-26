using System.Data;
using Microsoft.Extensions.Logging;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class ClientsServiceTests
    {
        private const int OrgId = 7;
        private const int ClientId = 3;
        private const string UserId = "user-1";
        private const string BlockedMessage =
            "Failed to delete item. There might be existing data associated to this item which is blocking the deletion.";

        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<IClientsRepo> _clients = new();
        private readonly Mock<ILogger<ClientsService>> _logger = new();
        private readonly InvalidOperationException _exception = new("Database down");
        private readonly Client _client = new() { ID = ClientId, AppUserID = UserId, OrgID = OrgId, Name = "Client" };
        private readonly ClientsService _service;

        public ClientsServiceTests()
        {
            _unitOfWork.Setup(u => u.Clients).Returns(_clients.Object);
            _service = new ClientsService(_unitOfWork.Object, _logger.Object);
        }

        [Fact]
        public async Task GetClientsForOrgReportsADatabaseError()
        {
            _clients.Setup(c => c.GetClientsForOrg(OrgId, UserId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.GetClientsForOrg(OrgId, UserId, CancellationToken.None);

            Assert.Equal("Error on getting clients", dto.AppError);
            Assert.Empty(dto.List);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task GetClientReportsADatabaseErrorNotNotFound()
        {
            _clients.Setup(c => c.GetClientAndRelatedFields(ClientId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.GetClientAndRelatedFields(OrgId, ClientId, CancellationToken.None);

            Assert.Equal("Error on getting client", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task AnErrorStartingTheTransactionIsHandledToo()
        {
            // The transaction may already be open when setting the active org fails
            _unitOfWork.Setup(u => u.BeginTransactionAsync(OrgId, It.IsAny<IsolationLevel>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(_exception);

            var dto = await _service.GetClientsForOrg(OrgId, UserId, CancellationToken.None);

            Assert.Equal("Error on getting clients", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task SaveClientRollsBackWhenTheRepoThrows()
        {
            _clients.Setup(c => c.SaveClient(_client, UserId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.SaveClient(OrgId, _client, UserId, CancellationToken.None);

            Assert.Equal("Error on save", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateClientRollsBackWhenTheRepoThrows()
        {
            _clients.Setup(c => c.UpdateClient(_client, UserId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.UpdateClient(OrgId, _client, UserId, CancellationToken.None);

            Assert.Equal("Error: Error on update", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteClientRollsBackWhenTheRepoThrows()
        {
            _clients.Setup(c => c.DeleteClient(ClientId, UserId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(_exception);

            var dto = await _service.DeleteClient(OrgId, ClientId, UserId, CancellationToken.None);

            Assert.Equal("Error: Error on delete", dto.AppError);
            VerifyLogged(LogLevel.Error, _exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task UpdateClientReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's client, so the repo reports no affected rows
            _clients.Setup(c => c.UpdateClient(_client, UserId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.UpdateClient(OrgId, _client, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task DeleteClientReturnsNotFoundWhenNoRowMatches()
        {
            _clients.Setup(c => c.DeleteClient(ClientId, UserId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.DeleteClient(OrgId, ClientId, UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
            VerifyRolledBack();
        }

        [Theory]
        [InlineData(PostgresErrorCodes.RestrictViolation)]
        [InlineData(PostgresErrorCodes.ForeignKeyViolation)]
        public async Task DeleteClientExplainsWhenOtherDataBlocksIt(string sqlState)
        {
            var exception = new PostgresException("Database error", "ERROR", "ERROR", sqlState);
            _clients.Setup(c => c.DeleteClient(ClientId, UserId, It.IsAny<CancellationToken>(), null)).ThrowsAsync(exception);

            var dto = await _service.DeleteClient(OrgId, ClientId, UserId, CancellationToken.None);

            Assert.Equal(BlockedMessage, dto.AppError);
            VerifyLogged(LogLevel.Warning, exception);
            VerifyRolledBack();
        }

        [Fact]
        public async Task GetClientsForOrgReturnsTheList()
        {
            _clients.Setup(r => r.GetClientsForOrg(OrgId, UserId, It.IsAny<CancellationToken>(), null)).ReturnsAsync([_client]);

            var dto = await _service.GetClientsForOrg(OrgId, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Same(_client, Assert.Single(dto.List));
            VerifyCommitted();
        }

        [Fact]
        public async Task GetClientReturnsTheClient()
        {
            _clients.Setup(r => r.GetClientAndRelatedFields(ClientId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(_client);

            var dto = await _service.GetClientAndRelatedFields(OrgId, ClientId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Same(_client, dto.Client);
            VerifyCommitted();
        }

        [Fact]
        public async Task GetClientReturnsNotFoundWhenNoRowMatches()
        {
            // Row level security hides another org's row, so the repo returns null
            _clients.Setup(r => r.GetClientAndRelatedFields(ClientId, It.IsAny<CancellationToken>(), null)).ReturnsAsync((Client?)null);

            var dto = await _service.GetClientAndRelatedFields(OrgId, ClientId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
        }

        [Fact]
        public async Task SaveClientCommitsAndReportsTheStatus()
        {
            _clients.Setup(r => r.SaveClient(_client, UserId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.SaveClient(OrgId, _client, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal("Item saved", dto.Status);
            VerifyCommitted();
        }

        [Fact]
        public async Task SaveClientRefusesAClientCreatedForAnotherUser()
        {
            _client.AppUserID = "user-2";

            var dto = await _service.SaveClient(OrgId, _client, UserId, CancellationToken.None);

            Assert.Equal("Error: Cannot create clients for other users", dto.AppError);
            VerifyNoTransaction();
        }

        [Fact]
        public async Task UpdateClientCommitsAndReportsTheStatus()
        {
            _clients.Setup(r => r.UpdateClient(_client, UserId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.UpdateClient(OrgId, _client, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal("Item updated", dto.Status);
            VerifyCommitted();
        }

        [Fact]
        public async Task DeleteClientCommitsAndReportsTheStatus()
        {
            _clients.Setup(r => r.DeleteClient(ClientId, UserId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            var dto = await _service.DeleteClient(OrgId, ClientId, UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Equal("Item deleted", dto.Status);
            VerifyCommitted();
        }

        [Fact]
        public async Task SaveClientReportsWhenNothingIsInserted()
        {
            _clients.Setup(r => r.SaveClient(_client, UserId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);

            var dto = await _service.SaveClient(OrgId, _client, UserId, CancellationToken.None);

            Assert.Equal("Save failed", dto.AppError);
            VerifyRolledBack();
        }

        [Fact]
        public async Task ACancelledRequestIsRolledBackAndRethrown()
        {
            _clients.Setup(c => c.DeleteClient(ClientId, UserId, It.IsAny<CancellationToken>(), null))
                .ThrowsAsync(new OperationCanceledException());

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                _service.DeleteClient(OrgId, ClientId, UserId, new CancellationToken(canceled: true)));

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

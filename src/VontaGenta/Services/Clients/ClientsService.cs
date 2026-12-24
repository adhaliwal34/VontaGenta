using System.Data;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Mapping;

namespace VontaGenta.Services
{
    public class ClientsService : IClientsService
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<ClientsService> _logger;

        public ClientsService(
            IUnitOfWork unitOfWork, ILogger<ClientsService> logger)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
        }

        public async Task<GetClientsDTO> GetClientsForOrg(int activeOrgId, string userId, CancellationToken ct)
        {
            var dto = new GetClientsDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                dto.List = await _unitOfWork.Clients.GetClientsForOrg(activeOrgId, userId, ct);
                await _unitOfWork.CommitAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting clients for org {OrgId}", activeOrgId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on getting clients";
            }

            return dto;
        }

        public async Task<GetClientDTO> GetClientAndRelatedFields(int activeOrgId, int id, CancellationToken ct)
        {
            var dto = new GetClientDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                dto.Client = await _unitOfWork.Clients.GetClientAndRelatedFields(id, ct);

                if (dto.Client == null)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                await _unitOfWork.CommitAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting client {ClientId}", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on getting client";
            }

            return dto;
        }

        public async Task<SaveClientDTO> SaveClient(int activeOrgId, Client client, string userId, CancellationToken ct)
        {
            var dto = new SaveClientDTO();

            if (client.AppUserID != userId)
            {
                dto.AppError = "Error: Cannot create clients for other users";
                return dto;
            }

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                var affectedRows = await _unitOfWork.Clients.SaveClient(client, userId, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Item saved";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Save failed";
                    return dto;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving client for user {UserId}", userId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on save";
                return dto;
            }

            return dto;
        }

        public async Task<UpdateClientDTO> UpdateClient(int activeOrgId, Client client, string userId, CancellationToken ct)
        {
            var dto = new UpdateClientDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                var affectedRows = await _unitOfWork.Clients.UpdateClient(client, userId, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Item updated";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                    return dto;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating client {ClientId}", client.ID);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error: Error on update";
                return dto;
            }

            return dto;
        }

        public async Task<DeleteClientDTO> DeleteClient(int activeOrgId, int id, string userId, CancellationToken ct)
        {
            var dto = new DeleteClientDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                var affectedRows = await _unitOfWork.Clients.DeleteClient(id, userId, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Item deleted";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                    return dto;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.RestrictViolation or PostgresErrorCodes.ForeignKeyViolation)
            {
                // Postgres 18 reports a delete blocked by ON DELETE RESTRICT as a restrict violation.
                // Earlier versions report a foreign key violation.
                _logger.LogWarning(ex, "Client {ClientId} can't be deleted because other data refers to it", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Failed to delete item. There might be existing data associated to this item which is blocking the deletion.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting client {ClientId}", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error: Error on delete";
                return dto;
            }

            return dto;
        }

    }
}

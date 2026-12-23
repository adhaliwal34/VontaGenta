using System.Data;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Mapping;

namespace VontaGenta.Services
{
    public class CostEntriesService : ICostEntriesService
    {
        private const string ParentNotFoundMessage = "Error: Project, category or currency not found";

        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<CostEntriesService> _logger;

        public CostEntriesService(IUnitOfWork unitOfWork, ILogger<CostEntriesService> logger)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
        }

        public async Task<GetTotalCountCostEntryDTO> GetTotalCountCostEntriesForOrg(int activeOrgId, int year, int month, CancellationToken ct)
        {
            var dto = new GetTotalCountCostEntryDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                dto.Total = await _unitOfWork.CostEntries.GetTotalCountCostEntriesForOrg(activeOrgId, year, month, ct);
                await _unitOfWork.CommitAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting cost entries count for org {OrgId}", activeOrgId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error: Getting total count.";
            }

            return dto;
        }

        public async Task<GetCostEntriesDTO> GetCostEntriesForOrg(int activeOrgId, int year, int month, int page, int itemsPerPage, CancellationToken ct)
        {
            var dto = new GetCostEntriesDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                dto.List = await _unitOfWork.CostEntries.GetCostEntriesForOrg(activeOrgId, year, month, page, itemsPerPage, ct);
                await _unitOfWork.CommitAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting cost entries for org {OrgId}", activeOrgId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on getting cost entries";
            }

            return dto;
        }

        public async Task<GetCostEntryDTO> GetCostEntryAndRelatedFields(int activeOrgId, int id, CancellationToken ct)
        {
            var dto = new GetCostEntryDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                // RLS hides cost entries outside the active org, so they come back as not found.
                dto.CostEntry = await _unitOfWork.CostEntries.GetCostEntryAndRelatedFields(id, ct);
                await _unitOfWork.CommitAsync(ct);

                if (dto.CostEntry == null)
                {
                    dto.AppError = "Error: Not found";
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting cost entry {CostEntryId}", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on getting cost entry";
            }

            return dto;
        }

        public async Task<SaveCostEntryDTO> SaveCostEntry(int activeOrgId, CostEntry costEntry, string userId, CancellationToken ct)
        {
            var dto = new SaveCostEntryDTO();

            if (costEntry.AppUserID != userId)
            {
                dto.AppError = "Error: Cannot create cost entries for other users";
                return dto;
            }

            costEntry.OrgID = activeOrgId;

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                // 0 if the project or category isn't in the active org.
                var savedId = await _unitOfWork.CostEntries.SaveCostEntry(costEntry, ct);

                if (savedId > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.SavedID = savedId;
                    dto.Status = "Item saved";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = ParentNotFoundMessage;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
            {
                // The currency doesn't exist. A missing project or category inserts nothing instead.
                _logger.LogWarning(ex, "Cost entry for user {UserId} refers to a missing currency {CurrencyId}", userId, costEntry.CurrencyID);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = ParentNotFoundMessage;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving cost entry for user {UserId}", userId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on save";
            }

            return dto;
        }

        public async Task<UpdateCostEntryDTO> UpdateCostEntry(int activeOrgId, CostEntry costEntry, string userId, CancellationToken ct)
        {
            var dto = new UpdateCostEntryDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                // RLS hides cost entries outside the active org, so they come back as not found.
                var storedCostEntry = await _unitOfWork.CostEntries.GetCostEntry(costEntry.ID, ct);

                if (storedCostEntry == null)
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                // Only the cost entry creator can update it.
                if (storedCostEntry.AppUserID != userId)
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Action not allowed";
                    return dto;
                }

                // Mapping never overwrites the user or org.
                costEntry.MapTo(storedCostEntry);

                var affectedRows = await _unitOfWork.CostEntries.UpdateCostEntry(storedCostEntry, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Item updated";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
            {
                // The currency doesn't exist, or the project or category doesn't exist or is in another org.
                _logger.LogWarning(ex, "Cost entry {CostEntryId} can't be updated because its project, category or currency is missing", costEntry.ID);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = ParentNotFoundMessage;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating cost entry {CostEntryId}", costEntry.ID);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error: Error on update";
            }

            return dto;
        }

        public async Task<DeleteCostEntryDTO> DeleteCostEntry(int activeOrgId, int id, string userId, CancellationToken ct)
        {
            var dto = new DeleteCostEntryDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                // RLS hides cost entries outside the active org, so they come back as not found.
                var costEntry = await _unitOfWork.CostEntries.GetCostEntry(id, ct);

                if (costEntry == null)
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                // Only the cost entry creator can delete it.
                if (costEntry.AppUserID != userId)
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Action not allowed";
                    return dto;
                }

                var affectedRows = await _unitOfWork.CostEntries.DeleteCostEntry(costEntry, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Item deleted";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting cost entry {CostEntryId}", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error: Error on delete";
            }

            return dto;
        }
    }
}

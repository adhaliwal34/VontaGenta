using System.Data;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Mapping;

namespace VontaGenta.Services
{
    public class CostEntriesService : ICostEntriesService
    {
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

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
                dto.Total = await _unitOfWork.CostEntries.GetTotalCountCostEntriesForOrg(activeOrgId, year, month, ct);
                await _unitOfWork.CommitAsync(ct);
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                _logger.LogError(ex, "Error getting cost entries count");
                dto.AppError = "Error: Getting total count.";
            }

            return dto;
        }

        public async Task<GetCostEntriesDTO> GetCostEntriesForOrg(int activeOrgId, int year, int month, int page, int itemsPerPage, CancellationToken ct)
        {
            var dto = new GetCostEntriesDTO();

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
                dto.List = await _unitOfWork.CostEntries.GetCostEntriesForOrg(activeOrgId, year, month, page, itemsPerPage, ct);
                await _unitOfWork.CommitAsync(ct);
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                _logger.LogError(ex, "Error getting cost entries");
                dto.AppError = "Error on getting cost entries";
            }

            return dto;
        }

        public async Task<GetCostEntryDTO> GetCostEntryAndRelatedFields(int activeOrgId, int id, CancellationToken ct)
        {
            var dto = new GetCostEntryDTO();

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
                // RLS hides cost entries outside the active org, so they come back as not found.
                dto.CostEntry = await _unitOfWork.CostEntries.GetCostEntryAndRelatedFields(id, ct);
                await _unitOfWork.CommitAsync(ct);

                if (dto.CostEntry == null)
                {
                    dto.AppError = "Error: Not found";
                }
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                _logger.LogError(ex, "Error getting cost entry {CostEntryId}", id);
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
                // 0 if the project or category isn't in the active org.
                var savedId = await _unitOfWork.ExecuteInTransactionAsync(activeOrgId,
                    () => _unitOfWork.CostEntries.SaveCostEntry(costEntry, ct), ct: ct);

                if (savedId > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.SavedID = savedId;
                    dto.Status = "Item saved";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Save failed";
                }
            }
            catch (Exception ex)
            {
                // No-op if ExecuteInTransactionAsync or CommitAsync already ended the transaction.
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                _logger.LogError(ex, "Error saving cost entry");
                dto.AppError = "Error on save";
            }

            return dto;
        }

        public async Task<UpdateCostEntryDTO> UpdateCostEntry(int activeOrgId, CostEntry costEntry, string userId, CancellationToken ct)
        {
            var dto = new UpdateCostEntryDTO();

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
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

                // 0 if the new project or category isn't in the cost entry's org (composite FKs).
                var affectedRows = await _unitOfWork.CostEntries.UpdateCostEntry(storedCostEntry, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Item updated";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Update failed";
                }
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                _logger.LogError(ex, "Error updating cost entry {CostEntryId}", costEntry.ID);
                dto.AppError = "Error: Error on update";
            }

            return dto;
        }

        public async Task<DeleteCostEntryDTO> DeleteCostEntry(int activeOrgId, int id, string userId, CancellationToken ct)
        {
            var dto = new DeleteCostEntryDTO();

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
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
                    dto.AppError = "Failed to delete item. There might be existing data associated to this item which is blocking the deletion.";
                }
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                _logger.LogError(ex, "Error deleting cost entry {CostEntryId}", id);
                dto.AppError = "Error: Error on delete";
            }

            return dto;
        }
    }
}

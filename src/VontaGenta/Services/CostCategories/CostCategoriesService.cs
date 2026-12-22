using System.Data;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Mapping;

namespace VontaGenta.Services
{
    public class CostCategoriesService : ICostCategoriesService
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<CostCategoriesService> _logger;

        public CostCategoriesService(IUnitOfWork unitOfWork, ILogger<CostCategoriesService> logger)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
        }

        public async Task<GetCategoriesDTO> GetCategoriesForOrg(int activeOrgId, CancellationToken ct)
        {
            var dto = new GetCategoriesDTO();

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
                dto.List = await _unitOfWork.CostCategories.GetCategoriesForOrg(activeOrgId, ct);
                await _unitOfWork.CommitAsync(ct);
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                _logger.LogError(ex, "Error getting cost categories");
                dto.AppError = "Error on getting categories";
            }

            return dto;
        }

        public async Task<GetCategoryDTO> GetCategory(int activeOrgId, int id, CancellationToken ct)
        {
            var dto = new GetCategoryDTO();

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
                // RLS hides categories outside the active org, so they come back as not found.
                dto.Category = await _unitOfWork.CostCategories.GetCategory(id, ct);
                await _unitOfWork.CommitAsync(ct);

                if (dto.Category == null)
                {
                    dto.AppError = "Error: Not found";
                }
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                _logger.LogError(ex, "Error getting cost category {CategoryId}", id);
                dto.AppError = "Error on getting category";
            }

            return dto;
        }

        public async Task<SaveCategoryDTO> SaveCategory(int activeOrgId, Category category, string userId, CancellationToken ct)
        {
            var dto = new SaveCategoryDTO();

            if (category.AppUserID != userId)
            {
                dto.AppError = "Error: Cannot create categories for other users";
                return dto;
            }

            try
            {
                // The RLS policy rejects a category whose orgid isn't the active org.
                var affectedRows = await _unitOfWork.ExecuteInTransactionAsync(activeOrgId,
                    () => _unitOfWork.CostCategories.SaveCategory(category, ct), ct: ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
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
                _logger.LogError(ex, "Error saving cost category");
                dto.AppError = "Error on save";
            }

            return dto;
        }

        public async Task<UpdateCategoryDTO> UpdateCategory(int activeOrgId, Category category, CancellationToken ct)
        {
            var dto = new UpdateCategoryDTO();

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
                // RLS hides categories outside the active org, so they come back as not found.
                // Any member of the active org can edit its cost categories.
                var storedCategory = await _unitOfWork.CostCategories.GetCategory(category.ID, ct);

                if (storedCategory == null)
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                category.MapTo(storedCategory);

                var affectedRows = await _unitOfWork.CostCategories.UpdateCategory(storedCategory, ct);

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
                _logger.LogError(ex, "Error updating cost category {CategoryId}", category.ID);
                dto.AppError = "Error: Error on update";
            }

            return dto;
        }

        public async Task<DeleteCategoryDTO> DeleteCategory(int activeOrgId, int id, CancellationToken ct)
        {
            var dto = new DeleteCategoryDTO();

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
                // RLS hides categories outside the active org, so they come back as not found.
                // Any member of the active org can delete its cost categories.
                var category = await _unitOfWork.CostCategories.GetCategory(id, ct);

                if (category == null)
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                var affectedRows = await _unitOfWork.CostCategories.DeleteCategory(category, ct);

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
                _logger.LogError(ex, "Error deleting cost category {CategoryId}", id);
                dto.AppError = "Error: Error on delete";
            }

            return dto;
        }
    }
}

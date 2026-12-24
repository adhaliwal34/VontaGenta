using System.Data;
using Npgsql;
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

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                dto.List = await _unitOfWork.CostCategories.GetCategoriesForOrg(activeOrgId, ct);
                await _unitOfWork.CommitAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting cost categories for org {OrgId}", activeOrgId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on getting categories";
            }

            return dto;
        }

        public async Task<GetCategoryDTO> GetCategory(int activeOrgId, int id, CancellationToken ct)
        {
            var dto = new GetCategoryDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                // RLS hides categories outside the active org, so they come back as not found.
                dto.Category = await _unitOfWork.CostCategories.GetCategory(id, ct);
                await _unitOfWork.CommitAsync(ct);

                if (dto.Category == null)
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
                _logger.LogError(ex, "Error getting cost category {CategoryId}", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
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
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                if (!await IsOrgAdmin(activeOrgId, userId, ct))
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Action not allowed";
                    return dto;
                }

                // The RLS policy rejects a category whose orgid isn't the active org.
                var affectedRows = await _unitOfWork.CostCategories.SaveCategory(category, ct);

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
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving cost category for user {UserId}", userId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on save";
            }

            return dto;
        }

        public async Task<UpdateCategoryDTO> UpdateCategory(int activeOrgId, Category category, string userId, CancellationToken ct)
        {
            var dto = new UpdateCategoryDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                if (!await IsOrgAdmin(activeOrgId, userId, ct))
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Action not allowed";
                    return dto;
                }

                // RLS hides categories outside the active org, so they come back as not found.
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
                _logger.LogError(ex, "Error updating cost category {CategoryId}", category.ID);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error: Error on update";
            }

            return dto;
        }

        public async Task<DeleteCategoryDTO> DeleteCategory(int activeOrgId, int id, string userId, CancellationToken ct)
        {
            var dto = new DeleteCategoryDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                if (!await IsOrgAdmin(activeOrgId, userId, ct))
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Action not allowed";
                    return dto;
                }

                // RLS hides categories outside the active org, so they come back as not found.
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
                    dto.AppError = "Error: Not found";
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
                _logger.LogWarning(ex, "Cost category {CategoryId} can't be deleted because other data refers to it", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Failed to delete item. There might be existing data associated to this item which is blocking the deletion.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting cost category {CategoryId}", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error: Error on delete";
            }

            return dto;
        }

        // Only the org's admin can create, edit and delete its cost categories.
        private async Task<bool> IsOrgAdmin(int orgId, string userId, CancellationToken ct)
        {
            var org = await _unitOfWork.Orgs.GetOrg(orgId, userId, ct);

            return org != null && org.IsAdmin(userId);
        }
    }
}

using System.Data;
using VontaGenta.Data;
using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public class RevenuesService : IRevenuesService
    {
        private readonly IAppTimeZonesService _appTimeZonesService;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<RevenuesService> _logger;

        public RevenuesService(IAppTimeZonesService appTimeZonesService,
            IUnitOfWork unitOfWork,
            ILogger<RevenuesService> logger)
        {
            _appTimeZonesService = appTimeZonesService;
            _unitOfWork = unitOfWork;
            _logger = logger;
        }

        public async Task<GetRevenuesDTO> GetRevenues(int activeOrgId, DateTime? appDate, string timeZoneId, string userId, CancellationToken ct)
        {
            var dto = new GetRevenuesDTO
            {
                AppDate = appDate
            };

            if (dto.AppDate == null || dto.AppDate == DateTime.MinValue)
            {
                var todayUserTz = _appTimeZonesService.ConvertFromUtcToTimeZone(timeZoneId, DateTime.UtcNow);
                // Use midnight on date. Not interested in time.
                dto.AppDate = new DateTime(todayUserTz.Year, todayUserTz.Month, todayUserTz.Day, 0, 0, 0);
            }

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
                // The user's own revenues on the date.
                dto.List = await _unitOfWork.Revenues.GetRevenuesForOrgAndUser(activeOrgId, userId, dto.AppDate.Value, ct);
                await _unitOfWork.CommitAsync(ct);
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                _logger.LogError(ex, "Error getting revenues");
                dto.AppError = "Error on getting revenues";
            }

            return dto;
        }

        public async Task<GetRevenueDTO> GetRevenueAndRelatedFieldsById(int activeOrgId, int? id, string userId, CancellationToken ct)
        {
            var dto = new GetRevenueDTO();

            if (id == null || id <= 0)
            {
                dto.AppError = "Error: Not found";
                return dto;
            }

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
                // RLS hides revenues outside the active org, so they come back as not found.
                var revenue = await _unitOfWork.Revenues.GetRevenueAndRelatedFields(id.Value, ct);
                await _unitOfWork.CommitAsync(ct);

                // Only the revenue creator can see it.
                if (revenue == null || revenue.AppUserID != userId)
                {
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                dto.Revenue = revenue;
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                _logger.LogError(ex, "Error getting revenue {RevenueId}", id);
                dto.AppError = "Error on getting revenue";
            }

            return dto;
        }

        public GetRevenueDTO GetNewRevenue(string userId, string timeZoneId, DateTime? appDate)
        {
            Revenue revenue;

            try
            {
                revenue = new Revenue();

                revenue.AppUserID = userId;

                if (appDate != null)
                {
                    revenue.EntryDate = appDate.Value;
                }
                else
                {
                    var todayUserTz = _appTimeZonesService.ConvertFromUtcToTimeZone(timeZoneId, DateTime.UtcNow);
                    // Use midnight on date. Not interested in time.
                    revenue.EntryDate = new DateTime(todayUserTz.Year, todayUserTz.Month, todayUserTz.Day, 0, 0, 0);
                }
            }
            catch (Exception ex)
            {
                return new GetRevenueDTO { AppError = ex.Message };
            }

            return new GetRevenueDTO { Revenue = revenue };
        }


        public async Task<SaveRevenueDTO> SaveRevenue(int activeOrgId, Revenue revenue, string userId, CancellationToken ct)
        {
            var dto = new SaveRevenueDTO();

            revenue.AppUserID = userId;
            revenue.OrgID = activeOrgId;

            var errors = revenue.Validate();

            if (errors.Any())
            {
                dto.AppErrorList = errors.GetErrors();
                dto.AppError = "Error on save";
                return dto;
            }

            try
            {
                // 0 if the project isn't in the active org.
                var savedId = await _unitOfWork.ExecuteInTransactionAsync(activeOrgId,
                    () => _unitOfWork.Revenues.SaveRevenue(revenue, ct), ct: ct);

                if (savedId > 0)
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
                _logger.LogError(ex, "Error saving revenue");
                dto.AppError = "Error on save";
            }

            return dto;
        }


        public async Task<UpdateRevenueDTO> UpdateRevenue(int activeOrgId, Revenue updatedRevenue, string userId, CancellationToken ct)
        {
            var dto = new UpdateRevenueDTO();

            var errors = updatedRevenue.Validate();

            if (errors.Any())
            {
                dto.AppErrorList = errors.GetErrors();
                dto.AppError = "Error on update";
                return dto;
            }

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
                // RLS hides revenues outside the active org, so they come back as not found.
                var storedRevenue = await _unitOfWork.Revenues.GetRevenue(updatedRevenue.ID, ct);

                // Only the revenue creator can see or update it.
                if (storedRevenue == null || storedRevenue.AppUserID != userId)
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                // The update never changes the user or org. 0 if the new project isn't in
                // the revenue's org (composite FK).
                var affectedRows = await _unitOfWork.Revenues.UpdateRevenue(updatedRevenue, ct);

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
                _logger.LogError(ex, "Error updating revenue {RevenueId}", updatedRevenue.ID);
                dto.AppError = "Error on update";
            }

            return dto;
        }


        public async Task<DeleteRevenueDTO> DeleteRevenue(int activeOrgId, int? id, string userId, CancellationToken ct)
        {
            var dto = new DeleteRevenueDTO();

            if (id == null || id <= 0)
            {
                dto.AppError = "Error: Not found";
                return dto;
            }

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
                // RLS hides revenues outside the active org, so they come back as not found.
                var revenue = await _unitOfWork.Revenues.GetRevenue(id.Value, ct);

                // Only the revenue creator can see or delete it.
                if (revenue == null || revenue.AppUserID != userId)
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                var affectedRows = await _unitOfWork.Revenues.DeleteRevenue(id.Value, ct);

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
                _logger.LogError(ex, "Error deleting revenue {RevenueId}", id);
                dto.AppError = "Error on delete";
            }

            return dto;
        }
    }
}

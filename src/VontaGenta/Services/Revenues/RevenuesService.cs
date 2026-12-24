using System.Data;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public class RevenuesService : IRevenuesService
    {
        private const string ParentNotFoundMessage = "Error: Project or currency not found";
        private const string NotAllowedMessage = "Error: Action not allowed";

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

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                if (!await HasFinanceAccess(activeOrgId, userId, ct))
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = NotAllowedMessage;
                    return dto;
                }

                // Everyone's revenues in the org on the date.
                dto.List = await _unitOfWork.Revenues.GetRevenuesForOrg(activeOrgId, dto.AppDate.Value, ct);
                await _unitOfWork.CommitAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting revenues for user {UserId} in org {OrgId}", userId, activeOrgId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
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

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                if (!await HasFinanceAccess(activeOrgId, userId, ct))
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = NotAllowedMessage;
                    return dto;
                }

                // RLS hides revenues outside the active org, so they come back as not found.
                var revenue = await _unitOfWork.Revenues.GetRevenueAndRelatedFields(id.Value, ct);
                await _unitOfWork.CommitAsync(ct);

                if (revenue == null)
                {
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                dto.Revenue = revenue;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting revenue {RevenueId}", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on getting revenue";
            }

            return dto;
        }

        public GetRevenueDTO GetNewRevenue(string userId, string timeZoneId, DateTime? appDate)
        {
            var revenue = new Revenue { AppUserID = userId };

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
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                if (!await HasFinanceAccess(activeOrgId, userId, ct))
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = NotAllowedMessage;
                    return dto;
                }

                // 0 if the project isn't in the active org.
                var savedId = await _unitOfWork.Revenues.SaveRevenue(revenue, ct);

                if (savedId > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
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
                // The currency doesn't exist. A missing project inserts nothing instead.
                _logger.LogWarning(ex, "Revenue for user {UserId} refers to a missing currency {CurrencyId}", userId, revenue.CurrencyID);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = ParentNotFoundMessage;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving revenue for user {UserId}", userId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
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

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                if (!await HasFinanceAccess(activeOrgId, userId, ct))
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = NotAllowedMessage;
                    return dto;
                }

                // RLS hides revenues outside the active org, so they come back as not found.
                var storedRevenue = await _unitOfWork.Revenues.GetRevenue(updatedRevenue.ID, ct);

                if (storedRevenue == null)
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                // The update never changes the creator or org.
                var affectedRows = await _unitOfWork.Revenues.UpdateRevenue(updatedRevenue, ct);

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
                // The currency doesn't exist, or the project doesn't exist or is in another org.
                _logger.LogWarning(ex, "Revenue {RevenueId} can't be updated because its project or currency is missing", updatedRevenue.ID);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = ParentNotFoundMessage;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating revenue {RevenueId}", updatedRevenue.ID);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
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

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                if (!await HasFinanceAccess(activeOrgId, userId, ct))
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = NotAllowedMessage;
                    return dto;
                }

                // RLS hides revenues outside the active org, so they come back as not found.
                var revenue = await _unitOfWork.Revenues.GetRevenue(id.Value, ct);

                if (revenue == null)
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
                _logger.LogError(ex, "Error deleting revenue {RevenueId}", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on delete";
            }

            return dto;
        }

        // Only finance members and the org's admin can use revenues, whoever created them. [RequireFinance]
        // refuses everyone else first. Checking again here, in the transaction, is what enforces it.
        private Task<bool> HasFinanceAccess(int activeOrgId, string userId, CancellationToken ct) =>
            _unitOfWork.UserOrgRoles.HasRoleOrIsAdmin(userId, activeOrgId, OrgRoles.Finance, ct);
    }
}

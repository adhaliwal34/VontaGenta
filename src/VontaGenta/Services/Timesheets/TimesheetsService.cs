using System.Data;
using System.Globalization;
using VontaGenta.Data;
using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public class TimesheetsService : ITimesheetsService
    {
        private readonly IAppTimeZonesService _appTimeZonesService;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<TimesheetsService> _logger;

        public TimesheetsService(IAppTimeZonesService appTimeZonesService,
            IUnitOfWork unitOfWork,
            ILogger<TimesheetsService> logger)
        {
            _appTimeZonesService = appTimeZonesService;
            _unitOfWork = unitOfWork;
            _logger = logger;
        }

        public async Task<GetTimesheetsDTO> GetTimesheets(int activeOrgId, DateTime? fromDate, string timeZoneId, string userId, CancellationToken ct)
        {
            var dto = new GetTimesheetsDTO
            {
                FromDate = fromDate
            };

            if (dto.FromDate == null || dto.FromDate == DateTime.MinValue)
            {
                var today = DateTime.UtcNow;
                dto.FromDate = new DateTime(today.Year, today.Month, today.Day, 0, 0, 0);
            }

            var to = dto.FromDate.Value.AddHours(23).AddMinutes(59).AddSeconds(59);

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
                // The user's own timesheets in the period.
                dto.List = await _unitOfWork.Timesheets.GetTimesheetsForOrgAndUser(activeOrgId, userId, dto.FromDate.Value, to, ct);
                await _unitOfWork.CommitAsync(ct);
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                _logger.LogError(ex, "Error getting timesheets");
                dto.AppError = "Error on getting timesheets";
                return dto;
            }

            foreach (var timesheet in dto.List)
            {
                _appTimeZonesService.ConvertFromUtcToTimeZone(timeZoneId, timesheet);

                var taskDuration = timesheet.GetDuration();

                if (taskDuration != null)
                {
                    PopulateTotalTimePerProject(dto.TotalTimePerProject, timesheet, taskDuration.Value);

                    // TODO: document that the current implementation only displays hours and minutes up to a maximum of 23 hours and 59 minutes, days etc not supported.
                    dto.TimesheetDuration.Add(timesheet.ID, taskDuration.Value.ToString(@"hh\:mm", CultureInfo.InvariantCulture));
                }
            }

            return dto;
        }

        private static void PopulateTotalTimePerProject(Dictionary<string, TimeSpan> totalTime, Timesheet timesheet, TimeSpan taskDuration)
        {
            var projectIdName = $"{timesheet.Project?.ID}:{timesheet.Project?.Name}";

            totalTime[projectIdName] = totalTime.GetValueOrDefault(projectIdName) + taskDuration;
        }

        /*      public TaskServiceResponse EndPreviousTask(AppUser user)
        {
            var now = DateTime.UtcNow;
            // End the previous timesheet if possible. Only search for a timesheet on the current UTC date.
            var prev = _unitOfWork.Timesheets.GetClosestOpenPreviousTask(now, user.Id);

            if (prev == null)
            {
                return new TaskServiceResponse { Result = Result.NotFound };
            }

            if (!_timesheetAuthorisation.CanEdit(user, prev))
            {
                return new TaskServiceResponse { Result = Result.NotAuthorised };
            }

            prev.DateTimeEnd = now;

            var errors = prev.Validate();

            if (errors.Any())
            {
                return new TaskServiceResponse { Result = Result.FailedValidation, ValidationErrors = errors.GetErrors() };
            }

            try
            {
                _unitOfWork.Timesheets.UpdateTask(prev);
                _unitOfWork.Timesheets.Save();
            }
            catch (DbUpdateConcurrencyException ex)
            {
                return new TaskServiceResponse { Result = Result.Failure, Message = ex.Message };
            }
            catch (Exception ex)
            {
                return new TaskServiceResponse { Result = Result.Failure, Message = ex.Message };
            }

            return new TaskServiceResponse { Result = Result.Success };
        }
        */

        public async Task<GetTimesheetDTO> GetTimesheetAndRelatedFieldsById(int activeOrgId, int? id, string timeZoneId, CancellationToken ct)
        {
            var dto = new GetTimesheetDTO();

            if (id == null || id <= 0)
            {
                dto.AppError = "Error: Not found";
                return dto;
            }

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
                // RLS hides timesheets outside the active org, so they come back as not found.
                // Any org member can view a timesheet. Only its creator can change it.
                var timesheet = await _unitOfWork.Timesheets.GetTimesheetAndRelatedFields(id.Value, ct);
                await _unitOfWork.CommitAsync(ct);

                if (timesheet == null)
                {
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                _appTimeZonesService.ConvertFromUtcToTimeZone(timeZoneId, timesheet);
                dto.Timesheet = timesheet;
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                _logger.LogError(ex, "Error getting timesheet {TimesheetId}", id);
                dto.AppError = "Error on getting timesheet";
            }

            return dto;
        }

        public GetTimesheetDTO GetNewTimesheet(string userId, string timeZoneId, DateTime? start)
        {
            Timesheet timesheet;

            try
            {
                timesheet = new Timesheet();

                var now = start.HasValue ? start.Value : DateTime.UtcNow;
                now = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, DateTimeKind.Unspecified);  // necessary to discard the milliseconds and the Z letter.
                timesheet.DateTimeStart = now;
                timesheet.AppUserID = userId;

                _appTimeZonesService.ConvertFromUtcToTimeZone(timeZoneId, timesheet);
            }
            catch (Exception ex)
            {
                return new GetTimesheetDTO { AppError = ex.Message };
            }

            return new GetTimesheetDTO { Timesheet = timesheet };
        }

        public async Task<SaveTimesheetDTO> SaveTimesheet(int activeOrgId, Timesheet timesheet, string userId, string timeZoneId, CancellationToken ct)
        {
            var dto = new SaveTimesheetDTO();

            timesheet.AppUserID = userId;
            timesheet.OrgID = activeOrgId;

            try
            {
                _appTimeZonesService.ConvertFromTimeZoneToUtc(timeZoneId, timesheet);

                var errors = timesheet.Validate();

                if (errors.Any())
                {
                    dto.AppErrorList = errors.GetErrors();
                    dto.AppError = "Error on save";
                    return dto;
                }

                // 0 if the project isn't in the active org.
                var savedId = await _unitOfWork.ExecuteInTransactionAsync(activeOrgId,
                    () => _unitOfWork.Timesheets.SaveTimesheet(timesheet, ct), ct: ct);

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
                _logger.LogError(ex, "Error saving timesheet");
                dto.AppError = "Error on save";
            }

            return dto;
        }

        public async Task<UpdateTimesheetDTO> UpdateTimesheet(int activeOrgId, Timesheet updatedTimesheet, string userId, string timeZoneId, CancellationToken ct)
        {
            var dto = new UpdateTimesheetDTO();

            try
            {
                _appTimeZonesService.ConvertFromTimeZoneToUtc(timeZoneId, updatedTimesheet);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error converting timesheet {TimesheetId} to UTC", updatedTimesheet.ID);
                dto.AppError = "Error on update";
                return dto;
            }

            var errors = updatedTimesheet.Validate();

            if (errors.Any())
            {
                dto.AppErrorList = errors.GetErrors();
                dto.AppError = "Error on update";
                return dto;
            }

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
                // RLS hides timesheets outside the active org, so they come back as not found.
                var storedTimesheet = await _unitOfWork.Timesheets.GetTimesheet(updatedTimesheet.ID, ct);

                // Only the timesheet creator can update it.
                if (storedTimesheet == null || storedTimesheet.AppUserID != userId)
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                // The update never changes the user or org. 0 if the new project isn't in
                // the timesheet's org (composite FK).
                var affectedRows = await _unitOfWork.Timesheets.UpdateTimesheet(updatedTimesheet, ct);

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
                _logger.LogError(ex, "Error updating timesheet {TimesheetId}", updatedTimesheet.ID);
                dto.AppError = "Error on update";
            }

            return dto;
        }

        public async Task<DeleteTimesheetDTO> DeleteTimesheet(int activeOrgId, int? id, string userId, CancellationToken ct)
        {
            var dto = new DeleteTimesheetDTO();

            if (id == null || id <= 0)
            {
                dto.AppError = "Error: Not found";
                return dto;
            }

            await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

            try
            {
                // RLS hides timesheets outside the active org, so they come back as not found.
                var timesheet = await _unitOfWork.Timesheets.GetTimesheet(id.Value, ct);

                // Only the timesheet creator can delete it.
                if (timesheet == null || timesheet.AppUserID != userId)
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                var affectedRows = await _unitOfWork.Timesheets.DeleteTimesheet(id.Value, ct);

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
                _logger.LogError(ex, "Error deleting timesheet {TimesheetId}", id);
                dto.AppError = "Error on delete";
            }

            return dto;
        }
    }
}

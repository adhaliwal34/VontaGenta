using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public interface ITimesheetsService
    {
        Task<GetTimesheetsDTO> GetTimesheets(int activeOrgId, DateTime? fromDate, string timeZoneId, string userId, CancellationToken ct);
        GetTimesheetDTO GetNewTimesheet(string userId, string timeZoneId, DateTime? startDate);
        Task<SaveTimesheetDTO> SaveTimesheet(int activeOrgId, Timesheet timesheet, string userId, string timeZoneId, CancellationToken ct);
        Task<UpdateTimesheetDTO> UpdateTimesheet(int activeOrgId, Timesheet updatedTimesheet, string userId, string timeZoneId, CancellationToken ct);
        Task<GetTimesheetDTO> GetTimesheetAndRelatedFieldsById(int activeOrgId, int? id, string timeZoneId, CancellationToken ct);
        Task<DeleteTimesheetDTO> DeleteTimesheet(int activeOrgId, int? id, string userId, CancellationToken ct);
    }
}

using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public interface ITimesheetsRepo
    {
        Task<Timesheet?> GetClosestOpenPreviousTimesheet(DateTime utcDateTime, string userId, CancellationToken ct);
        Task<Timesheet?> GetTimesheetAndRelatedFields(int id, CancellationToken ct);
        Task<Timesheet?> GetTimesheet(int id, CancellationToken ct);
        Task<List<Timesheet>> GetTimesheetsForOrgAndUser(int activeOrgId, string userId, DateTime fromDate, DateTime toDate, CancellationToken ct);
        Task<int> SaveTimesheet(Timesheet timesheet, CancellationToken ct);
        Task<int> UpdateTimesheet(Timesheet timesheet, CancellationToken ct);
        Task<int> DeleteTimesheet(int id, CancellationToken ct);
    }
}

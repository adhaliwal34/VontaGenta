using Npgsql;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public interface ITimesheetsRepo
    {
        Task<Timesheet?> GetClosestOpenPreviousTimesheet(DateTime utcDateTime, string userId, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<Timesheet?> GetTimesheetAndRelatedFields(int id, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<Timesheet?> GetTimesheet(int id, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<List<Timesheet>> GetTimesheetsForOrgAndUser(int activeOrgId, string userId, DateTime fromDate, DateTime toDate, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> SaveTimesheet(Timesheet timesheet, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> UpdateTimesheet(Timesheet timesheet, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> DeleteTimesheet(int id, CancellationToken ct, NpgsqlTransaction? tx = null);
    }
}

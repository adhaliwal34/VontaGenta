using Npgsql;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public interface ICostEntriesRepo
    {
        Task<int> GetTotalCountCostEntriesForOrg(int activeOrgId, int year, int month, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<List<CostEntry>> GetCostEntriesForOrg(int activeOrgId, int year, int month, int page, int itemsPerPage, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<CostEntry?> GetCostEntry(int id, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<CostEntry?> GetCostEntryAndRelatedFields(int id, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> SaveCostEntry(CostEntry costEntry, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> UpdateCostEntry(CostEntry costEntry, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> DeleteCostEntry(CostEntry costEntry, CancellationToken ct, NpgsqlTransaction? tx = null);
    }
}

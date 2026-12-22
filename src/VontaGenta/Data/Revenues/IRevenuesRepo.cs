using Npgsql;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public interface IRevenuesRepo
    {
        Task<List<Revenue>> GetRevenuesForOrgAndUser(int activeOrgId, string userId, DateTime appDate, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<Revenue?> GetRevenue(int id, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<Revenue?> GetRevenueAndRelatedFields(int id, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> SaveRevenue(Revenue revenue, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> UpdateRevenue(Revenue revenue, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> DeleteRevenue(int id, CancellationToken ct, NpgsqlTransaction? tx = null);
    }
}

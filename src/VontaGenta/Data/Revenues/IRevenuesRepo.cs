using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public interface IRevenuesRepo
    {
        Task<List<Revenue>> GetRevenuesForOrg(int activeOrgId, DateTime appDate, CancellationToken ct);
        Task<Revenue?> GetRevenue(int id, CancellationToken ct);
        Task<Revenue?> GetRevenueAndRelatedFields(int id, CancellationToken ct);
        Task<int> SaveRevenue(Revenue revenue, CancellationToken ct);
        Task<int> UpdateRevenue(Revenue revenue, CancellationToken ct);
        Task<int> DeleteRevenue(int id, CancellationToken ct);
    }
}

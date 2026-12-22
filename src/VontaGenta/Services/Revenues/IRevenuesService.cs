using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public interface IRevenuesService
    {
        Task<GetRevenuesDTO> GetRevenues(int activeOrgId, DateTime? appDate, string timeZoneId, string userId, CancellationToken ct);
        GetRevenueDTO GetNewRevenue(string userId, string timeZoneId, DateTime? appDate);
        Task<SaveRevenueDTO> SaveRevenue(int activeOrgId, Revenue revenue, string userId, CancellationToken ct);
        Task<UpdateRevenueDTO> UpdateRevenue(int activeOrgId, Revenue updatedRevenue, string userId, CancellationToken ct);
        Task<GetRevenueDTO> GetRevenueAndRelatedFieldsById(int activeOrgId, int? id, string userId, CancellationToken ct);
        Task<DeleteRevenueDTO> DeleteRevenue(int activeOrgId, int? id, string userId, CancellationToken ct);
    }
}

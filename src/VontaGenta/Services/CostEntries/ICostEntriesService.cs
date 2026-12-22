using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public interface ICostEntriesService
    {
        Task<DeleteCostEntryDTO> DeleteCostEntry(int activeOrgId, int id, string userId, CancellationToken ct);
        Task<GetTotalCountCostEntryDTO> GetTotalCountCostEntriesForOrg(int activeOrgId, int year, int month, CancellationToken ct);
        Task<GetCostEntriesDTO> GetCostEntriesForOrg(int activeOrgId, int year, int month, int page, int itemsPerPage, CancellationToken ct);
        Task<GetCostEntryDTO> GetCostEntryAndRelatedFields(int activeOrgId, int id, CancellationToken ct);
        Task<SaveCostEntryDTO> SaveCostEntry(int activeOrgId, CostEntry costEntry, string userId, CancellationToken ct);
        Task<UpdateCostEntryDTO> UpdateCostEntry(int activeOrgId, CostEntry costEntry, string userId, CancellationToken ct);
    }
}

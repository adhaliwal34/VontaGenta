using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public interface ICostCategoriesService
    {
        Task<GetCategoriesDTO> GetCategoriesForOrg(int activeOrgId, CancellationToken ct);
        Task<GetCategoryDTO> GetCategory(int activeOrgId, int id, CancellationToken ct);
        Task<SaveCategoryDTO> SaveCategory(int activeOrgId, Category category, string userId, CancellationToken ct);
        Task<UpdateCategoryDTO> UpdateCategory(int activeOrgId, Category category, string userId, CancellationToken ct);
        Task<DeleteCategoryDTO> DeleteCategory(int activeOrgId, int id, string userId, CancellationToken ct);
    }
}

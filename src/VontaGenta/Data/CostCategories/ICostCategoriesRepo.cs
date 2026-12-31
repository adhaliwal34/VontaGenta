using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public interface ICostCategoriesRepo
    {
        Task<List<Category>> GetCategoriesForOrg(int activeOrgId, CancellationToken ct);
        Task<Category?> GetCategory(int categoryId, CancellationToken ct);
        Task<int> SaveCategory(Category category, CancellationToken ct);
        Task<int> UpdateCategory(Category category, CancellationToken ct);
        Task<int> DeleteCategory(Category category, CancellationToken ct);
    }
}

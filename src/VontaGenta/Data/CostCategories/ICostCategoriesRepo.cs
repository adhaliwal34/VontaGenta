using Npgsql;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public interface ICostCategoriesRepo
    {
        Task<List<Category>> GetCategoriesForOrg(int activeOrgId, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<Category?> GetCategory(int categoryId, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> SaveCategory(Category category, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> UpdateCategory(Category category, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> DeleteCategory(Category category, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<bool> AllowGetCostCategory(int categoryId, string userId, CancellationToken ct);
    }
}

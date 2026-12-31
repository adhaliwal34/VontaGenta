
namespace VontaGenta.Data
{
    public interface IUserOrgRolesRepo
    {
        Task<bool> HasRoleOrIsAdmin(string userId, int orgId, string role, CancellationToken ct);
        Task<List<string>> GetUserIdsWithRole(int orgId, string role, CancellationToken ct);
        Task<int> AddRole(string userId, int orgId, string role, CancellationToken ct);
        Task<int> RemoveRole(string userId, int orgId, string role, CancellationToken ct);
    }
}

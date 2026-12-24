using Npgsql;

namespace VontaGenta.Data
{
    public interface IUserOrgRolesRepo
    {
        Task<bool> HasRoleOrIsAdmin(string userId, int orgId, string role, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<List<string>> GetUserIdsWithRole(int orgId, string role, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> AddRole(string userId, int orgId, string role, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> RemoveRole(string userId, int orgId, string role, CancellationToken ct, NpgsqlTransaction? tx = null);
    }
}

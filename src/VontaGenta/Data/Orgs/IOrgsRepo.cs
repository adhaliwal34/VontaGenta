using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public interface IOrgsRepo
    {
        Task<List<Org>> GetOrgs(string userId, CancellationToken ct);
        Task<Org?> GetOrg(int orgId, string userId, CancellationToken ct);
        Task<Org?> GetOrgAndRelatedFields(int orgId, string userId, CancellationToken ct);
        Task<List<Org>> GetOrgsByName(string name, CancellationToken ct);
        Task<int> SaveOrg(Org org, CancellationToken ct);
        Task<int> UpdateOrg(Org org, string userId, CancellationToken ct);
        Task<int> ChangeAdmin(int orgId, string newAdminUserId, string userId, CancellationToken ct);
        Task<int> DeleteOrg(Org org, string userId, CancellationToken ct);
    }
}

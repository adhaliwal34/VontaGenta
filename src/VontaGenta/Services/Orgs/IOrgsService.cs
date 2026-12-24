using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public interface IOrgsService
    {
        Task<ChangeOrgAdminDTO> ChangeAdmin(int id, string newAdminUserId, string userId, CancellationToken ct);
        Task<DeleteOrgDTO> DeleteOrg(int id, string userId, CancellationToken ct);
        Task<GetFinanceMembersDTO> GetFinanceMembers(int id, string userId, CancellationToken ct);
        Task<GetOrgDTO> GetOrgAsAdmin(int id, string userId, CancellationToken ct);
        Task<GetOrgDTO> GetOrgAndRelatedFields(int id, string userId, CancellationToken ct);
        Task<GetOrgsDTO> GetOrgs(string userId, CancellationToken ct);
        Task<SaveOrgDTO> SaveOrg(Org org, string userId, CancellationToken ct);
        Task<SetFinanceRoleDTO> SetFinanceRole(int id, string memberUserId, bool hasRole, string userId, CancellationToken ct);
        Task<UpdateOrgDTO> UpdateOrg(Org org, string userId, CancellationToken ct);
    }
}

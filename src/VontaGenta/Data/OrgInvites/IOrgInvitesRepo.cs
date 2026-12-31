using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public interface IOrgInvitesRepo
    {
        Task<List<OrgInvite>?> GetOrgInvites(int id, string userId, CancellationToken ct);
        Task<int> SaveOrgInvites(List<OrgInvite> orgInvites, CancellationToken ct);
        Task<List<OrgInvite>> GetAllInvitesToUser(string userId, CancellationToken ct);
        Task<int> AcceptOrgInvite(OrgInvite orgInvite, string userId, CancellationToken ct);
        Task<int> DeleteOrgInvite(OrgInvite orgInvite, string userId, CancellationToken ct);
        Task<OrgInvite?> GetOrgInvite(int orgInviteId, string userId, CancellationToken ct);
    }
}

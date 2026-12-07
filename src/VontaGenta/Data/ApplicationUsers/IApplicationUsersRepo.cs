using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public interface IApplicationUsersRepo
    {
        Task<ApplicationUser?> GetAppUserAndRelatedFields(string userId, CancellationToken ct);
        Task<IEnumerable<string>> GetUserIdsByEmails(IEnumerable<string> emails, CancellationToken ct);
    }
}

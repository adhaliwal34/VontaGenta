using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public interface IApplicationUsersRepo
    {
        Task<ApplicationUser?> GetAppUserAndRelatedFields(string userId, CancellationToken ct);
    }
}

using VontaGenta.Entities;

namespace VontaGenta.Services
{
    // Only use for reading data, for writes use UserManager
    public interface IApplicationUsersService
    {
        Task<ApplicationUser?> GetAppUserAndRelatedFields(string userId, CancellationToken ct);
    }
}

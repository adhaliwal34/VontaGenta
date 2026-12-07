using VontaGenta.Data;
using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public class ApplicationUsersService : IApplicationUsersService
    {
        private readonly IUnitOfWork _unitOfWork;

        public ApplicationUsersService(
            IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<ApplicationUser?> GetAppUserAndRelatedFields(string userId, CancellationToken ct)
        {
            return await _unitOfWork.ApplicationUsers.GetAppUserAndRelatedFields(userId, ct);
        }
    }
}

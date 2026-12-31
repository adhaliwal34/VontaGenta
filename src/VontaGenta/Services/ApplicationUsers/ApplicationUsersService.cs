using VontaGenta.Data;

namespace VontaGenta.Services
{
    public class ApplicationUsersService(IUnitOfWork unitOfWork) : IApplicationUsersService
    {
        // A database error isn't caught here. No page can do anything useful without the user, so they
        // get the error page and ASP.NET Core logs the exception.
        public async Task<GetApplicationUserDTO> GetAppUserAndRelatedFields(string userId, CancellationToken ct)
        {
            // Users have no row level security, so this single read needs no transaction.
            var dto = new GetApplicationUserDTO
            {
                User = await unitOfWork.ApplicationUsers.GetAppUserAndRelatedFields(userId, ct)
            };

            if (dto.User == null)
            {
                dto.AppError = "Error: Not found";
            }

            return dto;
        }
    }
}

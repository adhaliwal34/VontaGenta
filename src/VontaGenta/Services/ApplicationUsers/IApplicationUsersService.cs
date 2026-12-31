namespace VontaGenta.Services
{
    /// <summary>
    /// Reads users. Use UserManager to create, change or delete them.
    /// </summary>
    public interface IApplicationUsersService
    {
        /// <summary>
        /// Gets a user with their time zone. The only error it returns is that there's no such user.
        /// </summary>
        Task<GetApplicationUserDTO> GetAppUserAndRelatedFields(string userId, CancellationToken ct);
    }
}

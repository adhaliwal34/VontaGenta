namespace VontaGenta.Services
{
    public interface IDevUsersService
    {
        Task<CreateDevUsersDTO> CreateDevUsers(IReadOnlyList<DevUser> devUsers, CancellationToken ct);
    }
}

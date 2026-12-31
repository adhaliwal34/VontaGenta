using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public interface IClientsRepo
    {
        Task<List<Client>> GetClientsForOrg(int activeOrgId, string userId, CancellationToken ct);
        Task<Client?> GetClientAndRelatedFields(int clientId, CancellationToken ct);
        Task<int> SaveClient(Client client, string userId, CancellationToken ct);
        Task<int> UpdateClient(Client client, string userId, CancellationToken ct);

        /// <summary>
        /// Delete a client asynchronously.
        /// </summary>
        /// <param name="clientId">The client ID to delete.</param>
        /// <param name="userId">The ID of the user executing the command.</param>
        /// <param name="ct">The cancellation token.</param>
        /// <returns>1 for success. 0 if the active org has no such client.</returns>
        Task<int> DeleteClient(int clientId, string userId, CancellationToken ct);
    }
}

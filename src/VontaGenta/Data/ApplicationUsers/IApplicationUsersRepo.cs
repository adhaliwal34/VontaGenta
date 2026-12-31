namespace VontaGenta.Data
{
    /// <summary>
    /// Reads users. Use UserManager to create, change or delete them.
    /// </summary>
    public interface IApplicationUsersRepo
    {
        /// <summary>
        /// Gets the IDs of the users with these email addresses, ignoring case. Addresses that no user has are left out.
        /// </summary>
        Task<List<string>> GetUserIdsByEmails(IEnumerable<string> emails, CancellationToken ct);
    }
}

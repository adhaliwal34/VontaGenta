using System.Data;

namespace VontaGenta.Data
{
    public interface IUnitOfWork : IAsyncDisposable
    {
        IApplicationUsersRepo ApplicationUsers { get; }
        IClientsRepo Clients { get; }
        IProjectsRepo Projects { get; }
        ICostEntriesRepo CostEntries { get; }
        IAppTimeZonesRepo AppTimeZones { get; }
        ICostCategoriesRepo CostCategories { get; }
        ICurrenciesRepo Currencies { get; }
        IOrgInvitesRepo OrgInvites { get; }
        IOrgsRepo Orgs { get; }
        IRevenuesRepo Revenues { get; }
        ITimesheetsRepo Timesheets { get; }
        IUserOrgRolesRepo UserOrgRoles { get; }
        IUserOrgsRepo UserOrgs { get; }

        Task BeginTransactionAsync(IsolationLevel level = IsolationLevel.ReadCommitted, CancellationToken ct = default);
        Task BeginTransactionAsync(int orgId, IsolationLevel level = IsolationLevel.ReadCommitted, CancellationToken ct = default);
        Task CommitAsync(CancellationToken ct = default);
        Task RollbackAsync(CancellationToken ct = default);
    }
}

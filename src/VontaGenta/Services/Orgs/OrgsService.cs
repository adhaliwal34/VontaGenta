using System.Data;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Mapping;

namespace VontaGenta.Services
{
    public class OrgsService : IOrgsService
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<OrgsService> _logger;

        public OrgsService(IUnitOfWork unitOfWork, ILogger<OrgsService> logger)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
        }

        // A database error isn't caught here. The orgs page is no use without the list or the active
        // org, so the user gets the error page and ASP.NET Core logs the exception.
        public async Task<GetOrgsDTO> GetOrgs(string userId, CancellationToken ct)
        {
            var dto = new GetOrgsDTO();

            var orgs = await _unitOfWork.Orgs.GetOrgs(userId, ct);

            dto.List = orgs.Select(o => o.ToDTO()).ToList();

            var activeOrg = await _unitOfWork.UserOrgs.GetActiveOrg(userId, ct);

            if (activeOrg != null)
            {
                for (int i = 0; i < dto.List.Count; i++)
                {
                    if (dto.List[i].ID == activeOrg.ID)
                    {
                        dto.List[i].IsActive = true;
                        dto.ListHasActiveOrg = true;
                    }
                }
            }

            return dto;
        }

        public async Task<GetOrgDTO> GetOrgAndRelatedFields(int id, string userId, CancellationToken ct)
        {
            var dto = new GetOrgDTO();

            try
            {
                dto.Org = await _unitOfWork.Orgs.GetOrgAndRelatedFields(id, userId, ct);

                if (dto.Org == null)
                {
                    dto.AppError = "Error: Not found";
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting org {OrgId}", id);
                dto.AppError = "Error getting the org.";
            }

            return dto;
        }

        // Gets the org for a page that only its admin can use.
        public async Task<GetOrgDTO> GetOrgAsAdmin(int id, string userId, CancellationToken ct)
        {
            var dto = await GetOrgAndRelatedFields(id, userId, ct);

            if (dto.IsSuccess && !dto.Org.IsAdmin(userId))
            {
                dto.AppError = "Error: Action not allowed";
            }

            return dto;
        }

        public async Task<SaveOrgDTO> SaveOrg(Org org, string userId, CancellationToken ct)
        {
            var dto = new SaveOrgDTO();

            if (org.AppUserID != userId)
            {
                dto.AppError = "Error: Cannot create orgs for other users";
                return dto;
            }

            try
            {
                await _unitOfWork.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

                int affectedRows = await _unitOfWork.Orgs.SaveOrg(org, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Item saved";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Save failed";
                    return dto;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving org for user {UserId}", userId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on save";
                return dto;
            }

            return dto;
        }

        public async Task<UpdateOrgDTO> UpdateOrg(Org org, string userId, CancellationToken ct)
        {
            var dto = new UpdateOrgDTO();

            try
            {
                var storedOrg = await _unitOfWork.Orgs.GetOrg(org.ID, userId, ct);

                if (storedOrg == null)
                {
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                if (!storedOrg.IsAdmin(userId))
                {
                    dto.AppError = "Error: Action not allowed";
                    return dto;
                }

                // Mapping should never overwrite the creator or the admin
                org.MapTo(storedOrg);

                await _unitOfWork.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

                int affectedRows = await _unitOfWork.Orgs.UpdateOrg(storedOrg, userId, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Item updated";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                    return dto;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating org {OrgId}", org.ID);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error: Error on update";
                return dto;
            }

            return dto;
        }

        public async Task<ChangeOrgAdminDTO> ChangeAdmin(int id, string newAdminUserId, string userId, CancellationToken ct)
        {
            var dto = new ChangeOrgAdminDTO();

            try
            {
                var org = await _unitOfWork.Orgs.GetOrg(id, userId, ct);

                if (org == null)
                {
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                if (!org.IsAdmin(userId))
                {
                    dto.AppError = "Error: Action not allowed";
                    return dto;
                }

                if (org.IsAdmin(newAdminUserId))
                {
                    dto.AppError = "Error: You are already the admin of this org.";
                    return dto;
                }

                await _unitOfWork.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

                int affectedRows = await _unitOfWork.Orgs.ChangeAdmin(id, newAdminUserId, userId, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Admin changed";
                }
                else
                {
                    // The user stopped being the admin after the org was loaded.
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Action not allowed";
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
            {
                _logger.LogWarning(ex, "User {NewAdminUserId} can't be the admin of org {OrgId} because they aren't a member", newAdminUserId, id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error: The new admin must be a member of the org.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error changing the admin of org {OrgId}", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error changing the admin";
            }

            return dto;
        }

        // Gets the org's members and which of them have the finance role, for the org's admin.
        public async Task<GetFinanceMembersDTO> GetFinanceMembers(int id, string userId, CancellationToken ct)
        {
            var dto = new GetFinanceMembersDTO();

            try
            {
                var org = await _unitOfWork.Orgs.GetOrg(id, userId, ct);

                if (org == null)
                {
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                if (!org.IsAdmin(userId))
                {
                    dto.AppError = "Error: Action not allowed";
                    return dto;
                }

                dto.Org = org;
                dto.Members = await _unitOfWork.UserOrgs.GetUsersInOrg(id, ct);
                dto.FinanceUserIds = [.. await _unitOfWork.UserOrgRoles.GetUserIdsWithRole(id, OrgRoles.Finance, ct)];
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting the finance members of org {OrgId}", id);
                dto.AppError = "Error getting the finance members.";
            }

            return dto;
        }

        // Gives a member the finance role or takes it away. It's not an error if nothing needed to change.
        public async Task<SetFinanceRoleDTO> SetFinanceRole(int id, string memberUserId, bool hasRole, string userId, CancellationToken ct)
        {
            var dto = new SetFinanceRoleDTO();

            try
            {
                var org = await _unitOfWork.Orgs.GetOrg(id, userId, ct);

                if (org == null)
                {
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                if (!org.IsAdmin(userId))
                {
                    dto.AppError = "Error: Action not allowed";
                    return dto;
                }

                await _unitOfWork.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

                if (hasRole)
                {
                    await _unitOfWork.UserOrgRoles.AddRole(memberUserId, id, OrgRoles.Finance, ct);
                }
                else
                {
                    await _unitOfWork.UserOrgRoles.RemoveRole(memberUserId, id, OrgRoles.Finance, ct);
                }

                await _unitOfWork.CommitAsync(ct);
                dto.Status = hasRole ? "Finance member added" : "Finance member removed";
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
            {
                _logger.LogWarning(ex, "User {MemberUserId} can't have the finance role in org {OrgId} because they aren't a member", memberUserId, id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error: Only members of the org can have the finance role.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error changing the finance role of user {MemberUserId} in org {OrgId}", memberUserId, id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error changing the finance members";
            }

            return dto;
        }

        public async Task<DeleteOrgDTO> DeleteOrg(int id, string userId, CancellationToken ct)
        {
            var dto = new DeleteOrgDTO();

            try
            {
                var org = await _unitOfWork.Orgs.GetOrg(id, userId, ct);

                if (org == null)
                {
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                if (!org.IsAdmin(userId))
                {
                    dto.AppError = "Error: Action not allowed";
                    return dto;
                }

                await _unitOfWork.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

                int affectedRows = await _unitOfWork.Orgs.DeleteOrg(org, userId, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Item deleted";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                    return dto;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.RestrictViolation or PostgresErrorCodes.ForeignKeyViolation)
            {
                // Postgres 18 reports a delete blocked by ON DELETE RESTRICT as a restrict violation.
                // Earlier versions report a foreign key violation.
                _logger.LogWarning(ex, "Org {OrgId} can't be deleted because other data refers to it", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Failed to delete the org. Existing data might be blocking the deletion.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting org {OrgId}", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on delete";
                return dto;
            }

            return dto;
        }
    }
}

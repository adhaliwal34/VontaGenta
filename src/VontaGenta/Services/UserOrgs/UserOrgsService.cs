using System.Data;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public class UserOrgsService : IUserOrgsService
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<UserOrgsService> _logger;

        public UserOrgsService(IUnitOfWork unitOfWork, ILogger<UserOrgsService> logger)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
        }

        public async Task<GetUserOrgsDTO> GetUsersInOrg(int orgId, CancellationToken ct)
        {
            var dto = new GetUserOrgsDTO();

            try
            {
                dto.List = await _unitOfWork.UserOrgs.GetUsersInOrg(orgId, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting users in org {OrgId}", orgId);
                dto.AppError = "Error getting the members of the org.";
            }

            return dto;
        }

        public async Task<LeaveOrgDTO> LeaveOrg(string userId, int orgId, CancellationToken ct)
        {
            var dto = new LeaveOrgDTO();

            try
            {
                var org = await _unitOfWork.Orgs.GetOrg(orgId, userId, ct);

                if (org == null)
                {
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                if (org.IsAdmin(userId))
                {
                    dto.AppError = LeaveOrgDTO.AdminCannotLeave;
                    return dto;
                }

                await _unitOfWork.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

                int affectedRows = await _unitOfWork.UserOrgs.LeaveOrg(userId, orgId, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Left organisation";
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
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
            {
                // The user was made the admin after the org was loaded.
                _logger.LogWarning(ex, "User {UserId} can't leave org {OrgId} because they are its admin", userId, orgId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = LeaveOrgDTO.AdminCannotLeave;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error leaving org {OrgId} for user {UserId}", orgId, userId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on leaving org";
                return dto;
            }

            return dto;
        }

        public async Task<SetActiveOrgDTO> SetActiveOrg(string userId, int orgId, CancellationToken ct)
        {
            var dto = new SetActiveOrgDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

                int affectedRows = await _unitOfWork.UserOrgs.SetActiveOrg(userId, orgId, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Active org set";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Failed to set active org.";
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
                _logger.LogError(ex, "Error setting active org {OrgId} for user {UserId}", orgId, userId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on setting active org";
                return dto;
            }

            return dto;
        }

        // A database error isn't caught here. No page that needs the active org can do anything
        // useful without it, so the user gets the error page and ASP.NET Core logs the exception.
        public async Task<GetActiveOrgDTO> GetActiveOrg(string userId, CancellationToken ct)
        {
            var dto = new GetActiveOrgDTO
            {
                Org = await _unitOfWork.UserOrgs.GetActiveOrg(userId, ct)
            };

            if (dto.Org == null)
            {
                dto.AppError = "Active org not found";
            }

            return dto;
        }

        // True for finance members and the org's admin. A database error isn't caught, as in GetActiveOrg.
        public Task<bool> HasFinanceAccess(string userId, int orgId, CancellationToken ct) =>
            _unitOfWork.UserOrgRoles.HasRoleOrIsAdmin(userId, orgId, OrgRoles.Finance, ct);
    }
}

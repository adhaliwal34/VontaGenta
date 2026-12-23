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

        public async Task<GetOrgDTO> GetOrg(int id, string userId, CancellationToken ct)
        {
            var dto = new GetOrgDTO();

            try
            {
                dto.Org = await _unitOfWork.Orgs.GetOrg(id, userId, ct);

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

                // Mapping should never overwrite user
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

                if (org.AppUserID != userId)
                {
                    dto.AppError = "Error: Not found";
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
                dto.AppError = "Failed to delete the org. Existing data or unanswered invites might be blocking the deletion.";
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

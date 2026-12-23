using System.Data;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Mapping;

namespace VontaGenta.Services
{
    public class ProjectsService : IProjectsService
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<ProjectsService> _logger;

        public ProjectsService(IUnitOfWork unitOfWork, ILogger<ProjectsService> logger)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
        }

        public async Task<GetProjectsDTO> GetProjectsForOrg(int activeOrgId, CancellationToken ct)
        {
            var dto = new GetProjectsDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                dto.List = await _unitOfWork.Projects.GetProjectsForOrg(activeOrgId, ct);
                await _unitOfWork.CommitAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting projects for org {OrgId}", activeOrgId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on getting projects";
            }

            return dto;
        }

        public async Task<GetProjectDTO> GetProjectAndRelatedFields(int activeOrgId, int id, CancellationToken ct)
        {
            var dto = new GetProjectDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                dto.Project = await _unitOfWork.Projects.GetProjectAndRelatedFields(id, ct);
                await _unitOfWork.CommitAsync(ct);

                if (dto.Project == null)
                {
                    dto.AppError = "Error: Not found";
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting project {ProjectId}", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on getting project";
            }

            return dto;
        }

        public async Task<SaveProjectDTO> SaveProject(int activeOrgId, Project project, string userId, CancellationToken ct)
        {
            var dto = new SaveProjectDTO();

            if (project.AppUserID != userId)
            {
                dto.AppError = "Error: Cannot create projects for other users";
                return dto;
            }

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                var affectedRows = await _unitOfWork.Projects.SaveProject(project, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Item saved";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    // Nothing is inserted when the client doesn't exist or is in another org.
                    dto.AppError = "Error: Client not found";
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving project for user {UserId}", userId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error on save";
            }

            return dto;
        }

        public async Task<UpdateProjectDTO> UpdateProject(int activeOrgId, Project project, string userId, CancellationToken ct)
        {
            var dto = new UpdateProjectDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                // RLS hides projects outside the active org, so they come back as not found.
                var storedProject = await _unitOfWork.Projects.GetProject(project.ID, ct);

                if (storedProject == null)
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                // Only the project creator can update it.
                if (storedProject.AppUserID != userId)
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: action not allowed";
                    return dto;
                }

                project.MapTo(storedProject);

                var affectedRows = await _unitOfWork.Projects.UpdateProject(storedProject, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Item updated";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
            {
                // The client doesn't exist or is in another org.
                _logger.LogWarning(ex, "Project {ProjectId} can't be moved to client {ClientId}", project.ID, project.ClientID);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error: Client not found";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating project {ProjectId}", project.ID);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error: Error on update";
            }

            return dto;
        }

        public async Task<DeleteProjectDTO> DeleteProject(int activeOrgId, int id, string userId, CancellationToken ct)
        {
            var dto = new DeleteProjectDTO();

            try
            {
                await _unitOfWork.BeginTransactionAsync(activeOrgId, IsolationLevel.ReadCommitted, ct);

                // RLS hides projects outside the active org, so they come back as not found.
                var project = await _unitOfWork.Projects.GetProject(id, ct);

                if (project == null)
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
                    return dto;
                }

                // Only the project creator can delete it.
                if (project.AppUserID != userId)
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: action not allowed";
                    return dto;
                }

                var affectedRows = await _unitOfWork.Projects.DeleteProject(project, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Item deleted";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error: Not found";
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
                _logger.LogWarning(ex, "Project {ProjectId} can't be deleted because other data refers to it", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Failed to delete item. There might be existing data associated to this item which is blocking the deletion.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting project {ProjectId}", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error: Error on delete";
            }

            return dto;
        }
    }
}

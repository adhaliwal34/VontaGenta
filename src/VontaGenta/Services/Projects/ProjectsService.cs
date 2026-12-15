using System.Data;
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

        public async Task<GetProjectsDTO> GetProjectsForMemberOrg(string userId, int orgId, CancellationToken ct)
        {
            var dto = new GetProjectsDTO();

            dto.List = await _unitOfWork.Projects.GetProjectsForMemberOrg(userId, orgId, ct);

            return dto;
        }

        public async Task<GetProjectDTO> GetProject(int id, string userId, CancellationToken ct)
        {
            var dto = new GetProjectDTO();

            if (!await _unitOfWork.Projects.AllowGetProject(id, userId, ct))
            {
                dto.AppError = "Error: Not found";
                return dto;
            }

            dto.Project = await _unitOfWork.Projects.GetProject(id, ct);

            if (dto.Project == null)
            {
                dto.AppError = "Error: Not found";
                return dto;
            }

            return dto;
        }

        public async Task<GetProjectDTO> GetProjectAndRelatedFields(int id, string userId, CancellationToken ct)
        {
            var dto = new GetProjectDTO();

            if (!await _unitOfWork.Projects.AllowGetProject(id, userId, ct))
            {
                dto.AppError = "Error: Not found";
                return dto;
            }

            dto.Project = await _unitOfWork.Projects.GetProjectAndRelatedFields(id, ct);

            if (dto.Project == null)
            {
                dto.AppError = "Error: Not found";
                return dto;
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
                var affectedRows = await _unitOfWork.ExecuteInTransactionAsync(activeOrgId,
                    () => _unitOfWork.Projects.SaveProject(project, ct), ct: ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Item saved";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Save failed";
                }
            }
            catch (Exception ex)
            {
                // No-op if ExecuteInTransactionAsync or CommitAsync already ended the transaction.
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                _logger.LogError(ex, "Error saving project");
                dto.AppError = "Error on save";
            }

            return dto;
        }

        public async Task<UpdateProjectDTO> UpdateProject(Project project, string userId, CancellationToken ct)
        {
            var dto = new UpdateProjectDTO();

            if (!await _unitOfWork.Projects.AllowGetProject(project.ID, userId, ct))
            {
                dto.AppError = "Error: Not found";
                return dto;
            }

            var storedProject = await _unitOfWork.Projects.GetProject(project.ID, ct);

            if (storedProject == null)
            {
                dto.AppError = "Error: Not found";
                return dto;
            }

            project.MapTo(storedProject);

            if (!await _unitOfWork.Projects.AllowUpdateProject(storedProject.ID, userId, ct))
            {
                dto.AppError = "Error: action not allowed";
                return dto;
            }

            await _unitOfWork.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

            try
            {
                var result = await _unitOfWork.Projects.UpdateProject(storedProject, ct);

                if (result > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Item updated";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(ct);
                    dto.AppError = "Error: Error on update";
                    return dto;
                }
            }
            catch (Exception)
            {
                await _unitOfWork.RollbackAsync(ct);
                // TODO log error
                dto.AppError = "Error: Error on update";
                return dto;
            }

            return dto;
        }

        public async Task<DeleteProjectDTO> DeleteProject(int id, string userId, CancellationToken ct)
        {
            var dto = new DeleteProjectDTO();

            if (!await _unitOfWork.Projects.AllowGetProject(id, userId, ct))
            {
                dto.AppError = "Error: Not found";
                return dto;
            }

            var project = await _unitOfWork.Projects.GetProject(id, ct);

            if (project == null)
            {
                dto.AppError = "Error: Not found";
                return dto;
            }

            if (!await _unitOfWork.Projects.AllowUpdateProject(project.ID, userId, ct))
            {
                dto.AppError = "Error: action not allowed";
                return dto;
            }

            await _unitOfWork.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

            try
            {
                var affectedRows = await _unitOfWork.Projects.DeleteProject(project, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Item deleted";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(ct);
                    dto.AppError = "Failed to delete item. There might be existing data associated to this item which is blocking the deletion.";
                    return dto;
                }
            }
            catch (Exception)
            {
                await _unitOfWork.RollbackAsync(ct);
                // TODO log error
                dto.AppError = "Error: Error on update";
                return dto;
            }

            return dto;
        }

    }
}

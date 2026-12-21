using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public interface IProjectsService
    {
        Task<DeleteProjectDTO> DeleteProject(int activeOrgId, int id, string userId, CancellationToken ct);
        Task<GetProjectsDTO> GetProjectsForOrg(int activeOrgId, CancellationToken ct);
        Task<GetProjectDTO> GetProjectAndRelatedFields(int activeOrgId, int id, CancellationToken ct);
        Task<SaveProjectDTO> SaveProject(int activeOrgId, Project project, string userId, CancellationToken ct);
        Task<UpdateProjectDTO> UpdateProject(int activeOrgId, Project project, string userId, CancellationToken ct);
    }
}

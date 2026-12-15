using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public interface IProjectsService
    {
        Task<DeleteProjectDTO> DeleteProject(int id, string userId, CancellationToken ct);
        Task<GetProjectsDTO> GetProjectsForMemberOrg(string userId, int orgId, CancellationToken ct);
        Task<GetProjectDTO> GetProject(int id, string userId, CancellationToken ct);
        Task<GetProjectDTO> GetProjectAndRelatedFields(int id, string userId, CancellationToken ct);
        Task<SaveProjectDTO> SaveProject(int activeOrgId, Project project, string userId, CancellationToken ct);
        Task<UpdateProjectDTO> UpdateProject(Project project, string userId, CancellationToken ct);
    }
}

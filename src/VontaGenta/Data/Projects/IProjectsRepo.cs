using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public interface IProjectsRepo
    {
        Task<List<Project>> GetProjectsForOrg(int activeOrgId, CancellationToken ct);
        Task<Project?> GetProject(int id, CancellationToken ct);
        Task<Project?> GetProjectAndRelatedFields(int id, CancellationToken ct);
        Task<int> SaveProject(Project project, CancellationToken ct);
        Task<int> UpdateProject(Project project, CancellationToken ct);
        Task<int> DeleteProject(Project project, CancellationToken ct);
    }
}

using Npgsql;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public interface IProjectsRepo
    {
        Task<List<Project>> GetProjectsForOrg(int activeOrgId, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<Project?> GetProject(int id, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<Project?> GetProjectAndRelatedFields(int id, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> SaveProject(Project project, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> UpdateProject(Project project, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<int> DeleteProject(Project project, CancellationToken ct, NpgsqlTransaction? tx = null);
        Task<bool> AllowGetProject(int projectId, string userId, CancellationToken ct);
    }
}

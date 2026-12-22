using Dapper;
using Npgsql;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public class ProjectsRepo : RepoBase, IProjectsRepo
    {
        private const string EntityName = "Project";

        public ProjectsRepo(IUnitOfWork uow, ILogger<ProjectsRepo> logger)
        : base(uow, logger)
        {
            Logger.LogInformation("ProjectsRepo instantiated");
        }

        public async Task<List<Project>> GetProjectsForOrg(int activeOrgId, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { OrgId = activeOrgId };
                var sql = @"SELECT
                        projects.*
                        ,aspnetusers.*
                        ,clients.*
                        ,orgs.*
                        FROM projects
                        INNER JOIN aspnetusers ON aspnetusers.id = projects.appuserid
                        INNER JOIN clients ON clients.id = projects.clientid
                        INNER JOIN orgs ON orgs.id = projects.orgid
                        WHERE projects.orgid = @OrgId
                        ORDER BY projects.startdate;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return (await Connection.QueryAsync<Project, AppUser, Client, Org, Project>(command, (project, appUser, client, org) =>
                {
                    project.User = appUser;
                    client.Org = org;
                    project.Client = client;
                    return project;
                })).ToList();
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                throw;
            }
        }

        public async Task<Project?> GetProject(int id, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { Id = id };
                var sql = @"SELECT
                        projects.*
                        FROM projects
                        WHERE projects.id = @Id;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return (await Connection.QueryAsync<Project>(command)).FirstOrDefault();
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                throw;
            }
        }

        public async Task<Project?> GetProjectAndRelatedFields(int id, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { Id = id };
                var sql = @"SELECT
                        projects.*
                        ,aspnetusers.*
                        ,clients.*
                        ,orgs.*
                        FROM projects
                        INNER JOIN aspnetusers ON aspnetusers.id = projects.appuserid
                        INNER JOIN clients ON clients.id = projects.clientid
                        INNER JOIN orgs ON orgs.id = projects.orgid
                        WHERE projects.id = @Id;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return (await Connection.QueryAsync<Project, AppUser, Client, Org, Project>(command, (project, appUser, client, org) =>
                {
                    project.User = appUser;
                    client.Org = org;
                    project.Client = client;
                    return project;
                })).FirstOrDefault();
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                throw;
            }
        }

        public async Task<int> SaveProject(Project project, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            if (project == null)
            {
                return 0;
            }

            var tran = tx ?? Transaction;

            var parameters = new { project.Name, project.Description, project.StartDate, project.EndDate, project.AppUserID, project.ClientID, project.OrgID };
            // Selecting from clients applies the clients RLS policy, so a client
            // outside the active org is not visible and no row is inserted.
            var sql = @"INSERT INTO projects (name, description, startdate, enddate, appuserid, clientid, orgid)
                        SELECT @Name, @Description, @StartDate, @EndDate, @AppUserID, @ClientID, @OrgID
                        FROM clients
                        WHERE clients.id = @ClientID;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: tran
            );

            return await Connection.ExecuteAsync(command);
        }

        public async Task<int> UpdateProject(Project project, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            if (project == null)
            {
                return 0;
            }

            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { project.ID, project.Name, project.Description, project.StartDate, project.EndDate, project.ClientID };
                var sql = @"UPDATE projects
                            SET name = @Name, description = @Description, startdate = @StartDate, enddate = @EndDate, clientid = @ClientID
                            WHERE projects.id = @ID;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return await Connection.ExecuteAsync(command);
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                return 0;
            }
        }

        public async Task<int> DeleteProject(Project project, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            if (project == null)
            {
                return 0;
            }

            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { project.ID };
                var sql = @"DELETE FROM projects WHERE projects.id = @ID;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return await Connection.ExecuteAsync(command);

            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                return 0;
            }
        }
    }
}

using Dapper;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public class ProjectsRepo : RepoBase, IProjectsRepo
    {
        private const string EntityName = "Project";

        public ProjectsRepo(UnitOfWork uow, ILogger<ProjectsRepo> logger)
        : base(uow, logger)
        {
            Logger.LogInformation("ProjectsRepo instantiated");
        }

        public async Task<List<Project>> GetProjectsForOrg(int activeOrgId, CancellationToken ct)
        {
            var parameters = new { OrgId = activeOrgId };
            var sql = @"SELECT
                    projects.*
                    ,aspnetusers.id, aspnetusers.firstnames, aspnetusers.lastname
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
                transaction: Transaction
            );

            return (await Connection.QueryAsync<Project, ApplicationUser, Client, Org, Project>(command, (project, appUser, client, org) =>
            {
                project.User = appUser;
                client.Org = org;
                project.Client = client;
                return project;
            })).ToList();
        }

        public async Task<Project?> GetProject(int id, CancellationToken ct)
        {
            var parameters = new { Id = id };
            var sql = @"SELECT
                    projects.*
                    FROM projects
                    WHERE projects.id = @Id;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: Transaction
            );

            return (await Connection.QueryAsync<Project>(command)).FirstOrDefault();
        }

        public async Task<Project?> GetProjectAndRelatedFields(int id, CancellationToken ct)
        {
            var parameters = new { Id = id };
            var sql = @"SELECT
                    projects.*
                    ,aspnetusers.id, aspnetusers.firstnames, aspnetusers.lastname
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
                transaction: Transaction
            );

            return (await Connection.QueryAsync<Project, ApplicationUser, Client, Org, Project>(command, (project, appUser, client, org) =>
            {
                project.User = appUser;
                client.Org = org;
                project.Client = client;
                return project;
            })).FirstOrDefault();
        }

        public async Task<int> SaveProject(Project project, CancellationToken ct)
        {
            if (project == null)
            {
                return 0;
            }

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
                transaction: Transaction
            );

            return await Connection.ExecuteAsync(command);
        }

        public async Task<int> UpdateProject(Project project, CancellationToken ct)
        {
            if (project == null)
            {
                return 0;
            }

            var parameters = new { project.ID, project.Name, project.Description, project.StartDate, project.EndDate, project.ClientID };
            var sql = @"UPDATE projects
                        SET name = @Name, description = @Description, startdate = @StartDate, enddate = @EndDate, clientid = @ClientID
                        WHERE projects.id = @ID;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: Transaction
            );

            return await Connection.ExecuteAsync(command);
        }

        public async Task<int> DeleteProject(Project project, CancellationToken ct)
        {
            if (project == null)
            {
                return 0;
            }

            var parameters = new { project.ID };
            var sql = @"DELETE FROM projects WHERE projects.id = @ID;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: Transaction
            );

            return await Connection.ExecuteAsync(command);
        }
    }
}

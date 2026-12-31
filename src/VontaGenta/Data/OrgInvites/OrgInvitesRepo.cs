using Dapper;
using VontaGenta.Entities;
using VontaGenta.Helpers;

namespace VontaGenta.Data
{
    public class OrgInvitesRepo : RepoBase, IOrgInvitesRepo
    {

        public OrgInvitesRepo(UnitOfWork uow, ILogger<OrgInvitesRepo> logger)
        : base(uow, logger)
        {
            Logger.LogInformation("OrgInvitesRepo instantiated");
        }

        // Get all invites to a org user is creator of.
        // id is an Org id. Returns null if the user isn't a member of the org.
        public async Task<List<OrgInvite>?> GetOrgInvites(int id, string userId, CancellationToken ct)
        {
            // TODO move authorisation checks to service
            // Checking User is a member of the org.
            var parameters1 = new { Id = id, AppUserID = userId };
            var sql1 = @"SELECT
                         1
                         FROM userorgs
                         WHERE orgid = @Id AND appuserid = @AppUserID;";

            var command = new CommandDefinition(
                sql1,
                parameters1,
                cancellationToken: ct
            );

            var result = Connection.ExecuteScalar<int>(command);

            if (result != 1)
            {
                return null;
            }

            var parameters2 = new { Id = id };
            var sql2 = @"SELECT
                        *
                        FROM orginvites
                        WHERE orgid = @Id;";

            command = new CommandDefinition(
                sql2,
                parameters2,
                cancellationToken: ct
            );

            return (await Connection.QueryAsync<OrgInvite>(command)).ToList();
        }

        public async Task<OrgInvite?> GetOrgInvite(int orgInviteId, string userId, CancellationToken ct)
        {
            var parameters = new { OrgInviteId = orgInviteId, AppUserId = userId };
            var sql = @"SELECT
                        orginvites.*
                        ,orgs.*
                        ,aspnetusers.id, aspnetusers.firstnames, aspnetusers.lastname
                        FROM orginvites
                        INNER JOIN orgs ON orgs.id = orginvites.orgid
                        INNER JOIN aspnetusers ON aspnetusers.id = orgs.appuserid
                        WHERE
                        orginvites.touserid = @AppUserId
                        AND orginvites.id = @OrgInviteId;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct
            );

            return (await Connection.QueryAsync<OrgInvite, Org, ApplicationUser, OrgInvite>(command, (orgInvite, org, appUser) =>
            {
                org.User = appUser;
                orgInvite.Org = org;
                return orgInvite;
            })).FirstOrDefault();
        }

        // Get all invites sent to a user.
        public async Task<List<OrgInvite>> GetAllInvitesToUser(string userId, CancellationToken ct)
        {
            var parameters = new { AppUserId = userId };
            var sql = @"SELECT
                        orginvites.*
                        ,orgs.*
                        ,aspnetusers.id, aspnetusers.firstnames, aspnetusers.lastname
                        FROM orginvites
                        INNER JOIN orgs ON orgs.id = orginvites.orgid
                        INNER JOIN aspnetusers ON aspnetusers.id = orgs.appuserid
                        WHERE
                        orginvites.touserid = @AppUserId;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct
            );

            return (await Connection.QueryAsync<OrgInvite, Org, ApplicationUser, OrgInvite>(command, (orgInvite, org, appUser) =>
            {
                org.User = appUser;
                orgInvite.Org = org;
                return orgInvite;
            })).ToList();
        }

        public async Task<int> SaveOrgInvites(List<OrgInvite> orgInvites, CancellationToken ct)
        {
            if (orgInvites.Count == 0)
            {
                // Not an error.
                return 0;
            }

            var dapperHelper = new DapperHelper();
            var colNames = new List<string> { "touserid", "orgid" };
            var sql = dapperHelper.PrepareBulkInsertStatement("orginvites", colNames, orgInvites.Count);

            // Prepare arguments
            var queryParams = new DynamicParameters();
            for (int i = 0; i < orgInvites.Count; i++)
            {
                queryParams.Add($"touserid{i}", orgInvites[i].ToUserID, System.Data.DbType.String);
                queryParams.Add($"orgid{i}", orgInvites[i].OrgID, System.Data.DbType.Int32);
            }

            var command = new CommandDefinition(
                sql,
                queryParams,
                cancellationToken: ct,
                transaction: Transaction
            );

            return await Connection.ExecuteAsync(command);
        }

        public async Task<int> AcceptOrgInvite(OrgInvite orgInvite, string userId, CancellationToken ct)
        {
            var parameters = new { AppUserID = userId, orgInvite.OrgID, orgInvite.ID };
            var sql = @"INSERT INTO userorgs (appuserid, orgid)
                        VALUES (@AppUserID, @OrgID);

                        DELETE FROM orginvites
                        WHERE id=@ID;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: Transaction
            );

            return await Connection.ExecuteAsync(command);
        }

        public async Task<int> DeleteOrgInvite(OrgInvite orgInvite, string userId, CancellationToken ct)
        {
            var parameters = new { ID = orgInvite.ID };
            var sql = @"DELETE FROM orginvites WHERE id=@ID;";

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

using Dapper;
using Npgsql;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public class OrgsRepo : RepoBase, IOrgsRepo
    {

        public OrgsRepo(IUnitOfWork uow, ILogger<OrgsRepo> logger)
        : base(uow, logger)
        {
            Logger.LogInformation("OrgsRepo instantiated");
        }

        // Get all orgs user is a member of.
        public async Task<List<Org>> GetOrgs(string userId, CancellationToken ct)
        {
            var parameters = new { AppUserId = userId };
            var sql = @"SELECT
                    orgs.*
                    ,aspnetusers.*
                    FROM userorgs
                    INNER JOIN orgs ON orgs.id = userorgs.orgid
                    INNER JOIN aspnetusers ON aspnetusers.id = orgs.appuserid
                    WHERE userorgs.appuserid = @AppUserId;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct
            );

            return (await Connection.QueryAsync<Org, AppUser, Org>(command, (org, appUser) =>
            {
                org.User = appUser;
                return org;
            })).ToList();
        }

        // Get org if user is a member.
        public async Task<Org?> GetOrg(int orgId, string userId, CancellationToken ct)
        {
            var parameters = new { Id = orgId, AppUserId = userId };
            var sql = @"SELECT
                    orgs.*
                    FROM userorgs
                    INNER JOIN orgs ON orgs.id = userorgs.orgid
                    WHERE
                    orgs.id = @Id
                    AND userorgs.appuserid = @AppUserId;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct
            );

            return await Connection.QueryFirstOrDefaultAsync<Org>(command);
        }

        // Get org if user is a member.
        public async Task<Org?> GetOrgAndRelatedFields(int orgId, string userId, CancellationToken ct)
        {
            var parameters = new { Id = orgId, AppUserId = userId };
            var sql = @"SELECT
                    orgs.*
                    ,creators.*
                    ,admins.*
                    FROM userorgs
                    INNER JOIN orgs ON orgs.id = userorgs.orgid
                    INNER JOIN aspnetusers creators ON creators.id = orgs.appuserid
                    INNER JOIN aspnetusers admins ON admins.id = orgs.adminuserid
                    WHERE
                    orgs.id = @Id
                    AND userorgs.appuserid = @AppUserId;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct
            );

            return (await Connection.QueryAsync<Org, AppUser, AppUser, Org>(command, (org, creator, admin) =>
            {
                org.User = creator;
                org.Admin = admin;
                return org;
            })).FirstOrDefault();
        }

        // Get every org with this exact name, whoever its members are. Names aren't unique. Don't show the result
        // to users, because they may not be members.
        public async Task<List<Org>> GetOrgsByName(string name, CancellationToken ct)
        {
            var parameters = new { Name = name };
            var sql = "SELECT orgs.* FROM orgs WHERE name = @Name;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct
            );

            return (await Connection.QueryAsync<Org>(command)).ToList();
        }

        // Returns the new org's ID.
        public async Task<int> SaveOrg(Org org, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            if (org == null)
            {
                return 0;
            }

            var tran = tx ?? Transaction;

            // The creator starts as the org's admin. The database checks at commit that the admin is a
            // member, which the second insert makes them.
            var parameters = new { org.Name, org.Description, org.AppUserID };
            var sql = @"INSERT INTO orgs (name, description, appuserid, adminuserid)
                        VALUES (@Name, @Description, @AppUserID, @AppUserID) RETURNING id;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: tran
            );

            var orgID = await Connection.QuerySingleAsync<int>(command);

            var parameters2 = new { OrgID = orgID, org.AppUserID };
            var sql2 = @"INSERT INTO userorgs (appuserid, orgid)
                        VALUES (@AppUserID, @OrgID);";

            command = new CommandDefinition(
                sql2,
                parameters2,
                cancellationToken: ct,
                transaction: tran
            );

            await Connection.ExecuteAsync(command);

            return orgID;
        }

        // Update the org if user is its admin.
        public async Task<int> UpdateOrg(Org org, string userId, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            if (org == null)
            {
                return 0;
            }

            var tran = tx ?? Transaction;

            var parameters = new { Id = org.ID, org.Name, org.Description, AdminUserId = userId };
            var sql = "UPDATE orgs SET name = @Name, description = @Description WHERE id = @Id AND adminuserid = @AdminUserId;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: tran
            );

            return await Connection.ExecuteAsync(command);
        }

        // Make another user the admin if user is the admin now. The database checks at commit that the new
        // admin is a member.
        public async Task<int> ChangeAdmin(int orgId, string newAdminUserId, string userId, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            var tran = tx ?? Transaction;

            var parameters = new { Id = orgId, NewAdminUserId = newAdminUserId, AdminUserId = userId };
            var sql = "UPDATE orgs SET adminuserid = @NewAdminUserId WHERE id = @Id AND adminuserid = @AdminUserId;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: tran
            );

            return await Connection.ExecuteAsync(command);
        }

        // Delete the org, with its members and invites, if user is its admin. If this returns 0 the caller must
        // roll back, because the members and invites have already been deleted.
        public async Task<int> DeleteOrg(Org org, string userId, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            if (org == null)
            {
                return 0;
            }

            var tran = tx ?? Transaction;

            // Delete all members of the Org.
            var parameters1 = new { Id = org.ID };
            var sql1 = "DELETE FROM userorgs WHERE orgid = @Id;";

            var command = new CommandDefinition(
                sql1,
                parameters1,
                cancellationToken: ct,
                transaction: tran
            );

            await Connection.ExecuteAsync(command);

            // Delete all unanswered invites to the Org.
            var parameters2 = new { Id = org.ID };
            var sql2 = "DELETE FROM orginvites WHERE orgid = @Id;";

            command = new CommandDefinition(
                sql2,
                parameters2,
                cancellationToken: ct,
                transaction: tran
            );

            await Connection.ExecuteAsync(command);

            var parameters3 = new { Id = org.ID, AdminUserId = userId };
            var sql3 = "DELETE FROM orgs WHERE id = @Id AND adminuserid = @AdminUserId;";

            command = new CommandDefinition(
                sql3,
                parameters3,
                cancellationToken: ct,
                transaction: tran
            );

            return await Connection.ExecuteAsync(command);
        }

    }
}

using Dapper;
using Npgsql;

namespace VontaGenta.Data
{
    public class UserOrgRolesRepo : RepoBase, IUserOrgRolesRepo
    {
        public UserOrgRolesRepo(IUnitOfWork uow, ILogger<UserOrgRolesRepo> logger)
        : base(uow, logger)
        {
            Logger.LogInformation("UserOrgRolesRepo instantiated");
        }

        // The org's admin has the rights of every role, without needing a row in userorgroles.
        public async Task<bool> HasRoleOrIsAdmin(string userId, int orgId, string role, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            var tran = tx ?? Transaction;

            var parameters = new { AppUserId = userId, OrgId = orgId, Role = role };
            var sql = @"SELECT
                    EXISTS (SELECT 1 FROM orgs WHERE id = @OrgId AND adminuserid = @AppUserId)
                    OR EXISTS (SELECT 1 FROM userorgroles WHERE orgid = @OrgId AND appuserid = @AppUserId AND role = @Role);";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: tran
            );

            return await Connection.QuerySingleAsync<bool>(command);
        }

        // Only members with a row in userorgroles, so the admin is usually not included.
        public async Task<List<string>> GetUserIdsWithRole(int orgId, string role, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            var tran = tx ?? Transaction;

            var parameters = new { OrgId = orgId, Role = role };
            var sql = "SELECT appuserid FROM userorgroles WHERE orgid = @OrgId AND role = @Role;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: tran
            );

            return (await Connection.QueryAsync<string>(command)).ToList();
        }

        // Returns 0 if the user already has the role. The foreign key rejects a user who isn't a member of the org.
        public async Task<int> AddRole(string userId, int orgId, string role, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            var tran = tx ?? Transaction;

            var parameters = new { AppUserId = userId, OrgId = orgId, Role = role };
            var sql = @"INSERT INTO userorgroles (appuserid, orgid, role)
                        VALUES (@AppUserId, @OrgId, @Role)
                        ON CONFLICT DO NOTHING;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: tran
            );

            return await Connection.ExecuteAsync(command);
        }

        public async Task<int> RemoveRole(string userId, int orgId, string role, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            var tran = tx ?? Transaction;

            var parameters = new { AppUserId = userId, OrgId = orgId, Role = role };
            var sql = "DELETE FROM userorgroles WHERE orgid = @OrgId AND appuserid = @AppUserId AND role = @Role;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: tran
            );

            return await Connection.ExecuteAsync(command);
        }
    }
}

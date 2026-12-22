using Dapper;
using Npgsql;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public class RevenuesRepo : RepoBase, IRevenuesRepo
    {

        public RevenuesRepo(IUnitOfWork uow, ILogger<RevenuesRepo> logger)
        : base(uow, logger)
        {
            Logger.LogInformation("RevenuesRepo instantiated");
        }

        // Only the user's own revenues. Other users' revenues in the org are not listed.
        public async Task<List<Revenue>> GetRevenuesForOrgAndUser(int activeOrgId, string userId, DateTime appDate, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { OrgId = activeOrgId, AppUserId = userId, EntryDate = appDate };
                var sql = @"SELECT
                        revenues.*
                        ,aspnetusers.*
                        ,currencies.*
                        ,projects.*
                        ,clients.*
                        ,orgs.*
                        FROM revenues
                        INNER JOIN aspnetusers ON aspnetusers.id = revenues.appuserid
                        INNER JOIN currencies ON currencies.id = revenues.currencyid
                        INNER JOIN projects ON projects.id = revenues.projectid
                        INNER JOIN clients ON clients.id = projects.clientid
                        INNER JOIN orgs ON orgs.id = revenues.orgid
                        WHERE
                            revenues.orgid = @OrgId
                            AND revenues.appuserid = @AppUserId
                            AND revenues.entrydate = @EntryDate;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return (await Connection.QueryAsync<Revenue, AppUser, Currency, Project, Client, Org, Revenue>(command, (revenue, appUser, currency, project, client, org) =>
                {
                    client.Org = org;
                    project.Client = client;
                    revenue.Project = project;
                    revenue.User = appUser;
                    revenue.Currency = currency;
                    return revenue;
                })).ToList();
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                throw;
            }
        }

        public async Task<Revenue?> GetRevenue(int id, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { Id = id };
                var sql = @"SELECT
                        revenues.*
                        FROM revenues
                        WHERE
                            revenues.id = @Id;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return (await Connection.QueryAsync<Revenue>(command)).FirstOrDefault();
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                throw;
            }
        }

        public async Task<Revenue?> GetRevenueAndRelatedFields(int id, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { Id = id };
                var sql = @"SELECT
                        revenues.*
                        ,projects.*
                        ,aspnetusers.*
                        ,currencies.*
                        FROM revenues
                        INNER JOIN projects ON projects.id = revenues.projectid
                        INNER JOIN aspnetusers ON aspnetusers.id = revenues.appuserid
                        INNER JOIN currencies ON currencies.id = revenues.currencyid
                        WHERE
                            revenues.id = @Id;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return (await Connection.QueryAsync<Revenue, Project, AppUser, Currency, Revenue>(command, (revenue, project, appUser, currency) =>
                {
                    revenue.User = appUser;
                    revenue.Project = project;
                    revenue.Currency = currency;
                    return revenue;
                })).FirstOrDefault();
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                throw;
            }
        }

        // Returns the new ID, or 0 if the project isn't in the active org.
        public async Task<int> SaveRevenue(Revenue revenue, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            if (revenue == null)
            {
                return 0;
            }

            var tran = tx ?? Transaction;

            var parameters = new { revenue.Description, revenue.Amount, revenue.CurrencyID, revenue.EntryDate, revenue.AppUserID, revenue.ProjectID, revenue.OrgID };
            // Selecting from projects applies its RLS policy, so a project outside the
            // active org is not visible and no row is inserted.
            var sql = @"INSERT INTO revenues (description, amount, currencyid, entrydate, appuserid, projectid, orgid)
                        SELECT @Description, @Amount, @CurrencyID, @EntryDate, @AppUserID, @ProjectID, @OrgID
                        FROM projects
                        WHERE projects.id = @ProjectID
                        RETURNING id;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: tran
            );

            return await Connection.QuerySingleOrDefaultAsync<int>(command);
        }

        public async Task<int> DeleteRevenue(int id, CancellationToken ct, NpgsqlTransaction? tx = null)
        {

            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { Id = id };
                var sql = @"DELETE FROM revenues WHERE revenues.id = @Id;";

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

        public async Task<int> UpdateRevenue(Revenue revenue, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            if (revenue == null)
            {
                return 0;
            }

            try
            {
                var tran = tx ?? Transaction;

                // AppUser and org are not modifiable. The composite FK rejects a project
                // from another org.
                var parameters = new { revenue.ID, revenue.Description, revenue.Amount, revenue.CurrencyID, revenue.EntryDate, revenue.ProjectID };
                var sql = @"UPDATE revenues
                            SET description = @Description, amount = @Amount, currencyid = @CurrencyID, entrydate = @EntryDate, projectid = @ProjectID
                            WHERE revenues.id = @Id;";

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

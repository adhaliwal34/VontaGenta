using Dapper;
using Npgsql;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public class CostEntriesRepo : RepoBase, ICostEntriesRepo
    {

        public CostEntriesRepo(IUnitOfWork uow, ILogger<CostEntriesRepo> logger)
        : base(uow, logger)
        {
            Logger.LogInformation("CostEntriesRepo instantiated");
        }

        // Includes cost entries made by other users in the org.
        public async Task<int> GetTotalCountCostEntriesForOrg(int activeOrgId, int year, int month, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { OrgId = activeOrgId, Year = year, Month = month };
                var sql = @"SELECT
                        Count(*)
                        FROM costentries
                        WHERE costentries.orgid = @OrgId
                            AND EXTRACT(YEAR FROM costentries.entrydate) = @Year
                            AND EXTRACT(MONTH FROM costentries.entrydate) = @Month;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return await Connection.QuerySingleAsync<int>(command);
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                throw;
            }
        }

        // Includes cost entries made by other users in the org.
        // Gets related fields too
        public async Task<List<CostEntry>> GetCostEntriesForOrg(int activeOrgId, int year, int month, int page, int itemsPerPage, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { OrgId = activeOrgId, Year = year, Month = month, Limit = itemsPerPage, Offset = (page - 1) * itemsPerPage };
                var sql = @"SELECT
                        costentries.*
                        ,aspnetusers.*
                        ,costcategories.*
                        ,currencies.*
                        ,projects.*
                        FROM costentries
                        INNER JOIN aspnetusers ON aspnetusers.id = costentries.appuserid
                        INNER JOIN costcategories ON costcategories.id = costentries.categoryid
                        INNER JOIN currencies ON currencies.id = costentries.currencyid
                        INNER JOIN projects ON projects.id = costentries.projectid
                        WHERE costentries.orgid = @OrgId
                            AND EXTRACT(YEAR FROM costentries.entrydate) = @Year
                            AND EXTRACT(MONTH FROM costentries.entrydate) = @Month
                        ORDER BY costentries.entrydate
                        LIMIT @Limit OFFSET @Offset;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return (await Connection.QueryAsync<CostEntry, AppUser, Category, Currency, Project, CostEntry>(command, (costEntry, appUser, category, currency, project) =>
                {
                    costEntry.Category = category;
                    costEntry.Project = project;
                    costEntry.User = appUser;
                    costEntry.Currency = currency;
                    return costEntry;
                })).ToList();
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                throw;
            }
        }

        public async Task<CostEntry?> GetCostEntry(int id, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { Id = id };
                var sql = @"SELECT
                        costentries.*
                        FROM costentries
                        WHERE costentries.id = @Id;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return (await Connection.QueryAsync<CostEntry>(command)).FirstOrDefault();
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                throw;
            }
        }

        public async Task<CostEntry?> GetCostEntryAndRelatedFields(int id, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { Id = id };
                var sql = @"SELECT
                        costentries.*
                        ,aspnetusers.*
                        ,projects.*
                        ,clients.*
                        ,orgs.*
                        ,costcategories.*
                        ,currencies.*
                        FROM costentries
                        INNER JOIN aspnetusers ON aspnetusers.id = costentries.appuserid
                        INNER JOIN projects ON projects.id = costentries.projectid
                        INNER JOIN clients ON clients.id = projects.clientid
                        INNER JOIN orgs ON orgs.id = costentries.orgid
                        INNER JOIN costcategories ON costcategories.id = costentries.categoryid
                        INNER JOIN currencies ON currencies.id = costentries.currencyid
                        WHERE costentries.id = @Id;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return (await Connection.QueryAsync<CostEntry, AppUser, Project, Client, Org, Category, Currency, CostEntry>(command, (costEntry, appUser, project, client, org, category, currency) =>
                {
                    costEntry.Category = category;
                    client.Org = org;
                    project.Client = client;
                    costEntry.Project = project;
                    costEntry.User = appUser;
                    costEntry.Currency = currency;
                    return costEntry;
                })).FirstOrDefault();
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                throw;
            }
        }

        // Returns the new ID, or 0 if the project or category isn't in the active org.
        public async Task<int> SaveCostEntry(CostEntry costEntry, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            if (costEntry == null)
            {
                return 0;
            }

            var tran = tx ?? Transaction;

            var parameters = new { costEntry.EntryDate, costEntry.Name, costEntry.Description, costEntry.CategoryID, costEntry.Amount, costEntry.CurrencyID, costEntry.AppUserID, costEntry.ProjectID, costEntry.OrgID };
            // Selecting from projects and costcategories applies their RLS policies, so a
            // project or category outside the active org is not visible and no row is inserted.
            var sql = @"INSERT INTO costentries (entrydate, name, description, categoryid, amount, currencyid, appuserid, projectid, orgid)
                        SELECT @EntryDate, @Name, @Description, @CategoryID, @Amount, @CurrencyID, @AppUserID, @ProjectID, @OrgID
                        FROM projects
                        INNER JOIN costcategories ON costcategories.id = @CategoryID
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

        public async Task<int> UpdateCostEntry(CostEntry costEntry, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            if (costEntry == null)
            {
                return 0;
            }

            try
            {
                var tran = tx ?? Transaction;

                // AppUser and org are not modifiable. The composite FKs reject a project
                // or category from another org.
                var parameters = new { costEntry.ID, costEntry.EntryDate, costEntry.Name, costEntry.Description, costEntry.CategoryID, costEntry.ProjectID, costEntry.Amount, costEntry.CurrencyID };
                var sql = @"UPDATE costentries
                            SET entrydate = @EntryDate
                            ,name = @Name
                            ,description = @Description
                            ,categoryid = @CategoryID
                            ,projectid = @ProjectID
                            ,amount = @Amount
                            ,currencyid = @CurrencyID
                            WHERE costentries.id = @ID;";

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

        public async Task<int> DeleteCostEntry(CostEntry costEntry, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            if (costEntry == null)
            {
                return 0;
            }

            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { Id = costEntry.ID };
                var sql = @"DELETE FROM costentries WHERE costentries.id = @Id;";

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

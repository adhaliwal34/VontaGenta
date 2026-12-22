using Dapper;
using Npgsql;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public class TimesheetsRepo : RepoBase, ITimesheetsRepo
    {

        public TimesheetsRepo(IUnitOfWork uow, ILogger<TimesheetsRepo> logger)
        : base(uow, logger)
        {
            Logger.LogInformation("TimesheetsRepo instantiated");
        }

        // Only the user's own timesheets. Other users' timesheets in the org are not listed.
        public async Task<List<Timesheet>> GetTimesheetsForOrgAndUser(int activeOrgId, string userId, DateTime fromDate, DateTime toDate, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { OrgId = activeOrgId, AppUserId = userId, FromDate = fromDate, ToDate = toDate };
                var sql = @"SELECT
                        timesheets.*
                        ,aspnetusers.*
                        ,projects.*
                        ,clients.*
                        ,orgs.*
                        FROM timesheets
                        INNER JOIN aspnetusers ON aspnetusers.id = timesheets.appuserid
                        INNER JOIN projects ON projects.id = timesheets.projectid
                        INNER JOIN clients ON clients.id = projects.clientid
                        INNER JOIN orgs ON orgs.id = timesheets.orgid
                        WHERE
                            timesheets.orgid = @OrgId
                            AND timesheets.appuserid = @AppUserId
                            AND (datetimestart <= @ToDate AND COALESCE(datetimeend, TIMESTAMP '2050-12-31') >= @FromDate);";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return (await Connection.QueryAsync<Timesheet, AppUser, Project, Client, Org, Timesheet>(command, (timesheet, appUser, project, client, org) =>
                {
                    client.Org = org;
                    project.Client = client;
                    timesheet.Project = project;
                    timesheet.User = appUser;
                    return timesheet;
                })).ToList();
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                throw;
            }
        }

        // Only returns an un-ended timesheet on the date specified if any timesheet can be found. Does not look back further than the specified date.
        // RLS limits it to the active org.
        public async Task<Timesheet?> GetClosestOpenPreviousTimesheet(DateTime utcDateTime, string userId, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            // start date time >= date with 0:0:0 time and less than equal to the given date time.
            var utcDateMidnight = new DateTime(utcDateTime.Year, utcDateTime.Month, utcDateTime.Day);
            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { AppUserId = userId, UtcDateTime = utcDateTime, UtcDateMidnight = utcDateMidnight };
                var sql = @"SELECT
                            timesheets.*
                            FROM timesheets
                            WHERE
                                timesheets.appuserid = @AppUserId
                                AND datetimestart >= @UtcDateMidnight
                                AND datetimestart <= @UtcDateTime
                                AND datetimeend is null
                                ORDER BY datetimestart DESC;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return (await Connection.QueryAsync<Timesheet>(command)).FirstOrDefault();
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                throw;
            }
        }

        public async Task<Timesheet?> GetTimesheet(int id, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { Id = id };
                var sql = @"SELECT
                        timesheets.*
                        FROM timesheets
                        WHERE
                            timesheets.id = @Id;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return (await Connection.QueryAsync<Timesheet>(command)).FirstOrDefault();
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                throw;
            }
        }

        public async Task<Timesheet?> GetTimesheetAndRelatedFields(int id, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { Id = id };
                var sql = @"SELECT
                        timesheets.*
                        ,aspnetusers.*
                        ,projects.*
                        ,clients.*
                        ,orgs.*
                        FROM timesheets
                        INNER JOIN aspnetusers ON aspnetusers.id = timesheets.appuserid
                        INNER JOIN projects ON projects.id = timesheets.projectid
                        INNER JOIN clients ON clients.id = projects.clientid
                        INNER JOIN orgs ON orgs.id = timesheets.orgid
                        WHERE
                            timesheets.id = @Id;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct,
                    transaction: tran
                );

                return (await Connection.QueryAsync<Timesheet, AppUser, Project, Client, Org, Timesheet>(command, (timesheet, appUser, project, client, org) =>
                {
                    timesheet.User = appUser;
                    client.Org = org;
                    project.Client = client;
                    timesheet.Project = project;
                    return timesheet;
                })).FirstOrDefault();
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                throw;
            }
        }

        // Returns the new ID, or 0 if the project isn't in the active org.
        public async Task<int> SaveTimesheet(Timesheet timesheet, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            if (timesheet == null)
            {
                return 0;
            }

            var tran = tx ?? Transaction;

            var parameters = new { timesheet.Name, timesheet.Description, timesheet.DateTimeStart, timesheet.DateTimeEnd, timesheet.AppUserID, timesheet.ProjectID, timesheet.OrgID };
            // Selecting from projects applies its RLS policy, so a project outside the
            // active org is not visible and no row is inserted.
            var sql = @"INSERT INTO timesheets (name, description, datetimestart, datetimeend, appuserid, projectid, orgid)
                        SELECT @Name, @Description, @DateTimeStart, @DateTimeEnd, @AppUserID, @ProjectID, @OrgID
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

        public async Task<int> DeleteTimesheet(int id, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            try
            {
                var tran = tx ?? Transaction;

                var parameters = new { Id = id };
                var sql = @"DELETE FROM timesheets WHERE timesheets.id = @Id;";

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

        public async Task<int> UpdateTimesheet(Timesheet timesheet, CancellationToken ct, NpgsqlTransaction? tx = null)
        {
            if (timesheet == null)
            {
                return 0;
            }

            try
            {
                var tran = tx ?? Transaction;

                // AppUser and org are not modifiable. The composite FK rejects a project
                // from another org.
                var parameters = new { timesheet.ID, timesheet.Name, timesheet.Description, timesheet.DateTimeStart, timesheet.DateTimeEnd, timesheet.ProjectID };
                var sql = @"UPDATE timesheets
                            SET name = @Name, description = @Description, datetimestart = @DateTimeStart, datetimeend = @DateTimeEnd, projectid = @ProjectID
                            WHERE timesheets.id = @Id;";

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

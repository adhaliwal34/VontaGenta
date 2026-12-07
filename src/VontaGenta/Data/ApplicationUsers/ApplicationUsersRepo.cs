using Dapper;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public class ApplicationUsersRepo : RepoBase, IApplicationUsersRepo
    {

        public ApplicationUsersRepo(IUnitOfWork uow, ILogger<ApplicationUsersRepo> logger)
        : base(uow, logger)
        {
            Logger.LogInformation("ApplicationUsersRepo instantiated");
        }

        // Currently all code creating an ApplicationUser must set the Timezone as it is marked as required.
        public async Task<ApplicationUser?> GetAppUserAndRelatedFields(string userId, CancellationToken ct)
        {

            var parameters = new { AppUserId = userId };
            var sql = @"SELECT
                    aspnetusers.id, aspnetusers.firstnames, aspnetusers.lastname, aspnetusers.timezoneid
                    ,apptimezones.*
                    FROM aspnetusers
                    INNER JOIN apptimezones ON apptimezones.id = aspnetusers.timezoneid
                    WHERE aspnetusers.id = @AppUserId;";
            var command = new CommandDefinition(
                                sql,
                                parameters,
                                cancellationToken: ct
                            );

            return (await Connection.QueryAsync<ApplicationUser, AppTimeZone, ApplicationUser>(command, (appUser, appTimeZone) =>
            {
                appUser.TimeZone = appTimeZone;
                return appUser;
            })).FirstOrDefault();
        }
    }
}

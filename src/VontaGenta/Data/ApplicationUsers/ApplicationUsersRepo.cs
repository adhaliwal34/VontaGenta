using Dapper;
using Microsoft.AspNetCore.Identity;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public class ApplicationUsersRepo : RepoBase, IApplicationUsersRepo
    {
        private readonly ILookupNormalizer _lookupNormalizer;

        public ApplicationUsersRepo(IUnitOfWork uow, ILookupNormalizer lookupNormalizer, ILogger<ApplicationUsersRepo> logger)
        : base(uow, logger)
        {
            _lookupNormalizer = lookupNormalizer;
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

        public async Task<IEnumerable<string>> GetUserIdsByEmails(IEnumerable<string> emails, CancellationToken ct)
        {
            var normalized = emails
                .Select(e => _lookupNormalizer.NormalizeEmail(e.Trim()))
                .Distinct()
                .ToArray();

            var parameters = new { Emails = normalized };
            var sql = @"SELECT id FROM aspnetusers WHERE normalizedemail = ANY(@Emails);";
            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct);

            return await Connection.QueryAsync<string>(command);
        }
    }
}

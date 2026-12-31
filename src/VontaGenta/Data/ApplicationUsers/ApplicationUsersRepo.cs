using Dapper;
using Microsoft.AspNetCore.Identity;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public class ApplicationUsersRepo : RepoBase, IApplicationUsersRepo
    {
        private readonly ILookupNormalizer _lookupNormalizer;

        public ApplicationUsersRepo(UnitOfWork uow, ILookupNormalizer lookupNormalizer, ILogger<ApplicationUsersRepo> logger)
            : base(uow, logger)
        {
            _lookupNormalizer = lookupNormalizer;
            Logger.LogInformation("ApplicationUsersRepo instantiated");
        }

        public async Task<ApplicationUser?> GetAppUserAndRelatedFields(string userId, CancellationToken ct)
        {
            var parameters = new { UserId = userId };
            var sql = @"SELECT
                    aspnetusers.id
                    ,aspnetusers.firstnames
                    ,aspnetusers.lastname
                    ,aspnetusers.timezoneid
                    ,apptimezones.*
                    FROM aspnetusers
                    INNER JOIN apptimezones ON apptimezones.id = aspnetusers.timezoneid
                    WHERE aspnetusers.id = @UserId;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: Transaction
            );

            return (await Connection.QueryAsync<ApplicationUser, AppTimeZone, ApplicationUser>(command, (user, timeZone) =>
            {
                user.TimeZone = timeZone;
                return user;
            })).FirstOrDefault();
        }

        public async Task<List<string>> GetUserIdsByEmails(IEnumerable<string> emails, CancellationToken ct)
        {
            // Identity normalises addresses in the same way when it saves them.
            var normalisedEmails = emails
                .Select(e => _lookupNormalizer.NormalizeEmail(e.Trim()))
                .Distinct()
                .ToArray();

            var parameters = new { Emails = normalisedEmails };
            var sql = @"SELECT aspnetusers.id
                    FROM aspnetusers
                    WHERE aspnetusers.normalizedemail = ANY(@Emails);";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: Transaction
            );

            return (await Connection.QueryAsync<string>(command)).ToList();
        }
    }
}

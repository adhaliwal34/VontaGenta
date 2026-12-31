using Dapper;
using Microsoft.AspNetCore.Identity;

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

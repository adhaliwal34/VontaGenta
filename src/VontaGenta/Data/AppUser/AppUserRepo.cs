using System.Security.Claims;
using Dapper;
using Microsoft.AspNetCore.Identity;
using Npgsql;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public class AppUserRepo : IAppUserRepo
    {
        private readonly UserManager<AppUser> _userManager;
        private readonly NpgsqlDataSource _dataSource;

        public AppUserRepo(UserManager<AppUser> userManager,
            NpgsqlDataSource dataSource)
        {
            _userManager = userManager;
            _dataSource = dataSource;
        }

        public async Task<AppUser?> GetAppUser(ClaimsPrincipal user)
        {
            return await _userManager.GetUserAsync(user);
        }

        public async Task<AppUser?> GetAppUserAndRelatedFields(string? email, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(email))
            {
                return null;
            }

            email = _userManager.NormalizeName(email);
            using (var connection = _dataSource.CreateConnection())
            {
                var parameters = new { Email = email };
                var sql = @"SELECT
                            aspnetusers.*
                            ,apptimezones.*
                            FROM aspnetusers
                            INNER JOIN apptimezones ON apptimezones.id = aspnetusers.timezoneid
                            WHERE aspnetusers.normalizedusername = @Email;";

                var command = new CommandDefinition(
                    sql,
                    parameters,
                    cancellationToken: ct
                );

                return (await connection.QueryAsync<AppUser, AppTimeZone, AppUser>(command, (appUser, appTimeZone) =>
                {
                    appUser.TimeZone = appTimeZone;
                    return appUser;
                })).FirstOrDefault();
            }
        }
    }
}

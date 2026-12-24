using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using VontaGenta.Entities;

namespace VontaGenta.DbTests
{
    /// <summary>
    /// Runs the app's create-dev-users command against the throwaway database. It runs in an empty folder
    /// with its settings in environment variables, so your own appsettings files aren't read.
    /// </summary>
    public class CreateDevUsersCommandTests(DatabaseFixture db)
    {
        private static readonly TimeSpan _timeout = TimeSpan.FromMinutes(1);

        private readonly string _id = Guid.NewGuid().ToString("N");
        private readonly string _password = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)) + "aA1!";

        private string OrgName => $"Dev org {_id}";
        private string AdminEmail => $"admin-{_id}@vontagenta.test";
        private string FinanceEmail => $"finance-{_id}@vontagenta.test";

        [Fact]
        public async Task UsersAndTheirOrgAreCreatedOnceAndLaterChangesAreKept()
        {
            var first = await RunAsync(ValidSettings());

            Assert.True(first.ExitCode == 0, first.Output);
            await using var conn = await db.OpenAdminConnectionAsync();
            var members = await GetMembersAsync(conn);
            Assert.Equal(
                [new Member(AdminEmail, true, true, false, "Europe/London"), new Member(FinanceEmail, false, true, true, "Etc/UTC")],
                members);

            var user = await conn.QuerySingleAsync<AppUser>("SELECT * FROM aspnetusers WHERE email = @AdminEmail", new { AdminEmail });
            Assert.True(user.EmailConfirmed);
            Assert.Equal(PasswordVerificationResult.Success,
                new PasswordHasher<AppUser>().VerifyHashedPassword(user, user.PasswordHash!, _password));

            // Changes that could be made in the app
            await conn.ExecuteAsync(
                """
                DELETE FROM userorgroles WHERE orgid = (SELECT id FROM orgs WHERE name = @OrgName);
                UPDATE userorgs SET isactive = false WHERE orgid = (SELECT id FROM orgs WHERE name = @OrgName);
                """, new { OrgName });

            var second = await RunAsync(ValidSettings());

            Assert.True(second.ExitCode == 0, second.Output);
            Assert.Contains($"User {AdminEmail} already exists.", second.Output, StringComparison.Ordinal);
            Assert.Equal(members.Select(m => m with { IsActive = false, IsFinance = false }), await GetMembersAsync(conn));
            Assert.Equal(1, await conn.ExecuteScalarAsync<int>("SELECT count(*)::int FROM orgs WHERE name = @OrgName", new { OrgName }));
        }

        [Fact]
        public async Task OneInvalidEntryMeansNoUserIsCreated()
        {
            var settings = ValidSettings();
            settings["DevUsers__1__Password"] = "weak";

            var result = await RunAsync(settings);

            Assert.Equal(1, result.ExitCode);
            Assert.Contains($"Entry 2 ({FinanceEmail}): Passwords must", result.Output, StringComparison.Ordinal);
            await AssertNothingCreatedAsync();
        }

        [Theory]
        [InlineData("Finance", "maybe", "DevUsers:1:Finance")]
        [InlineData("Organisation", "Dev Org", "'Organisation'")]
        public async Task AnEntryThatCantBeReadIsExplained(string field, string value, string expected)
        {
            var settings = ValidSettings();
            settings[$"DevUsers__1__{field}"] = value;

            var result = await RunAsync(settings);

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("Couldn't read DevUsers.", result.Output, StringComparison.Ordinal);
            Assert.Contains(expected, result.Output, StringComparison.Ordinal);
            await AssertNothingCreatedAsync();
        }

        [Fact]
        public async Task ItRefusesToRunOutsideDevelopment()
        {
            var result = await RunAsync(ValidSettings(), environment: "Production");

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("only runs in the Development environment", result.Output, StringComparison.Ordinal);
            await AssertNothingCreatedAsync();
        }

        private Dictionary<string, string> ValidSettings() => new()
        {
            ["DevUsers__0__Email"] = AdminEmail,
            ["DevUsers__0__FirstNames"] = "Ada",
            ["DevUsers__0__LastName"] = "Admin",
            ["DevUsers__0__Password"] = _password,
            ["DevUsers__0__Org"] = OrgName,
            ["DevUsers__1__Email"] = FinanceEmail,
            ["DevUsers__1__FirstNames"] = "Fin",
            ["DevUsers__1__LastName"] = "Member",
            ["DevUsers__1__Password"] = _password,
            ["DevUsers__1__TimeZone"] = "Etc/UTC",
            ["DevUsers__1__Org"] = OrgName,
            ["DevUsers__1__Finance"] = "true",
        };

        private async Task<(int ExitCode, string Output)> RunAsync(Dictionary<string, string> settings, string environment = "Development")
        {
            db.SkipIfNotConfigured();
            var workDir = Directory.CreateTempSubdirectory("vonta_dbtest_");
            try
            {
                var startInfo = new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, "VontaGenta.dll"), "create-dev-users"])
                {
                    WorkingDirectory = workDir.FullName,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                };
                startInfo.Environment.Remove("ASPNETCORE_CONTENTROOT");
                startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = environment;
                startInfo.Environment["ConnectionStrings__ApplicationDbContext"] = db.AppConnectionString;
                foreach (var (key, value) in settings)
                    startInfo.Environment[key] = value;

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
                timeout.CancelAfter(_timeout);
                using var process = Process.Start(startInfo)!;
                try
                {
                    var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
                    var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
                    await process.WaitForExitAsync(timeout.Token);
                    return (process.ExitCode, await stdout + await stderr);
                }
                finally
                {
                    if (!process.HasExited)
                        process.Kill(entireProcessTree: true);
                }
            }
            finally
            {
                workDir.Delete(recursive: true);
            }
        }

        private async Task<List<Member>> GetMembersAsync(NpgsqlConnection conn) =>
            (await conn.QueryAsync<Member>(
                """
                SELECT u.email, o.adminuserid = u.id AS isadmin, uo.isactive,
                    EXISTS (SELECT 1 FROM userorgroles r
                            WHERE r.appuserid = u.id AND r.orgid = o.id AND r.role = 'finance') AS isfinance,
                    tz.zoneid
                FROM orgs o
                INNER JOIN userorgs uo ON uo.orgid = o.id
                INNER JOIN aspnetusers u ON u.id = uo.appuserid
                INNER JOIN apptimezones tz ON tz.id = u.timezoneid
                WHERE o.name = @OrgName
                ORDER BY u.email
                """, new { OrgName })).ToList();

        private async Task AssertNothingCreatedAsync()
        {
            await using var conn = await db.OpenAdminConnectionAsync();
            Assert.Equal(0, await conn.ExecuteScalarAsync<int>(
                """
                SELECT (SELECT count(*) FROM aspnetusers WHERE email IN (@AdminEmail, @FinanceEmail))::int
                    + (SELECT count(*) FROM orgs WHERE name = @OrgName)::int
                """, new { AdminEmail, FinanceEmail, OrgName }));
        }

        private sealed record Member(string Email, bool IsAdmin, bool IsActive, bool IsFinance, string ZoneId);
    }
}

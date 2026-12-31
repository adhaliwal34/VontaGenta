using System.Text;
using Microsoft.AspNetCore.Identity;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Commands
{
    /// <summary>
    /// Creates a user with a confirmed email address from the command line, so a
    /// site with registration turned off (and no email or hCaptcha set up) can
    /// still be signed in to. The password goes through the same Identity
    /// validators and hasher as the Register page.
    ///
    ///   dotnet run --project src/VontaGenta -- create-user
    ///
    /// Answers are read from the console. When input is redirected, each answer is
    /// one line of stdin, in prompt order (the password is asked for twice).
    /// </summary>
    public static class CreateUserCommand
    {
        public const string Name = "create-user";

        private const string DefaultTimeZone = "Etc/UTC";

        public static bool IsRequested(string[] args) =>
            args.Length > 0 && args[0] == Name;

        public static async Task<int> RunAsync(IServiceProvider services, CancellationToken ct = default)
        {
            await using var scope = services.CreateAsyncScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var timeZoneListService = scope.ServiceProvider.GetRequiredService<ITimeZoneListService>();
            var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(CreateUserCommand));

            var email = Prompt("Email");
            var firstNames = Prompt("First names");
            var lastName = Prompt("Last name");

            var zoneId = Prompt($"Time zone, IANA ID [{DefaultTimeZone}]", allowEmpty: true);
            if (string.IsNullOrEmpty(zoneId))
            {
                zoneId = DefaultTimeZone;
            }

            List<AppTimeZone> timeZones;
            try
            {
                timeZones = (await timeZoneListService.GetTimeZones(ct)).List;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "Error getting time zones");
                timeZones = [];
            }

            if (timeZones.Count == 0)
            {
                await Console.Error.WriteLineAsync("Couldn't read time zones from the database. Check the connection string and that the schema and seed data are loaded.");
                return 1;
            }

            var timeZone = timeZones.Find(tz => string.Equals(tz.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase));
            if (timeZone == null)
            {
                await Console.Error.WriteLineAsync($"Unknown time zone '{zoneId}'. Use an ID from the apptimezones table, e.g. Europe/London.");
                return 1;
            }

            var password = PromptPassword("Password");
            if (password != PromptPassword("Confirm password"))
            {
                await Console.Error.WriteLineAsync("Passwords don't match.");
                return 1;
            }

            var user = new AppUser
            {
                UserName = email,
                Email = email,
                // There is no email to confirm with when registration is off.
                EmailConfirmed = true,
                FirstNames = firstNames,
                LastName = lastName,
                TimeZoneId = timeZone.ID,
            };

            var result = await userManager.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                {
                    await Console.Error.WriteLineAsync(error.Description);
                }
                return 1;
            }

            Console.WriteLine($"Created user {email}. Sign in, then create an org.");
            return 0;
        }

        private static string Prompt(string label, bool allowEmpty = false)
        {
            while (true)
            {
                Console.Write($"{label}: ");
                var value = Console.ReadLine()?.Trim()
                    ?? throw new InvalidOperationException($"No input for {label}.");
                if (allowEmpty || value.Length > 0)
                {
                    return value;
                }
            }
        }

        private static string PromptPassword(string label)
        {
            Console.Write($"{label}: ");

            if (Console.IsInputRedirected)
            {
                return Console.ReadLine()
                    ?? throw new InvalidOperationException($"No input for {label}.");
            }

            var password = new StringBuilder();
            while (true)
            {
                var key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter)
                {
                    Console.WriteLine();
                    return password.ToString();
                }
                if (key.Key == ConsoleKey.Backspace)
                {
                    if (password.Length > 0)
                    {
                        password.Length--;
                    }
                }
                else if (!char.IsControl(key.KeyChar))
                {
                    password.Append(key.KeyChar);
                }
            }
        }
    }
}

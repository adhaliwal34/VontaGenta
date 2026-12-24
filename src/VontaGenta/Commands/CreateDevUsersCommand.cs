using VontaGenta.Services;

namespace VontaGenta.Commands
{
    /// <summary>
    /// Creates the users in the DevUsers list in configuration, and their orgs, so
    /// a rebuilt development database can be used straight away. Only runs in the
    /// Development environment.
    ///
    ///   dotnet run --project src/VontaGenta -- create-dev-users
    ///
    /// The list is normally in appsettings.Development.json, which is gitignored.
    /// The first user listed for a new org becomes its admin. It can be run again:
    /// users, orgs and memberships that already exist aren't changed.
    /// </summary>
    public static class CreateDevUsersCommand
    {
        public const string Name = "create-dev-users";

        private const string SectionName = "DevUsers";

        public static bool IsRequested(string[] args) =>
            args.Length > 0 && args[0] == Name;

        public static async Task<int> RunAsync(IServiceProvider services, CancellationToken ct = default)
        {
            await using var scope = services.CreateAsyncScope();

            var environment = scope.ServiceProvider.GetRequiredService<IHostEnvironment>();
            if (!environment.IsDevelopment())
            {
                await Console.Error.WriteLineAsync($"{Name} only runs in the Development environment. This is {environment.EnvironmentName}.");
                return 1;
            }

            List<DevUser>? devUsers;
            try
            {
                // Without ErrorOnUnknownConfiguration, an entry that can't be read is left out without an error
                devUsers = scope.ServiceProvider.GetRequiredService<IConfiguration>()
                    .GetSection(SectionName).Get<List<DevUser>>(options => options.ErrorOnUnknownConfiguration = true);
            }
            catch (InvalidOperationException ex)
            {
                // A misspelt field, or a value of the wrong type such as "Finance": "maybe". For a wrong type, the
                // inner exception says which value it was.
                var details = (ex.InnerException as InvalidOperationException ?? ex).Message;
                await Console.Error.WriteLineAsync($"Couldn't read {SectionName}. {details}");
                return 1;
            }

            if (devUsers is not { Count: > 0 })
            {
                await Console.Error.WriteLineAsync($"No users to create. Add a {SectionName} list to appsettings.Development.json, as shown in the README.");
                return 1;
            }

            var dto = await scope.ServiceProvider.GetRequiredService<IDevUsersService>().CreateDevUsers(devUsers, ct);

            foreach (var message in dto.Messages)
            {
                Console.WriteLine(message);
            }

            if (dto.IsSuccess)
            {
                return 0;
            }

            await Console.Error.WriteLineAsync(dto.AppError);
            foreach (var (label, error) in dto.AppErrorList)
            {
                await Console.Error.WriteLineAsync($"  {label}: {error}");
            }
            return 1;
        }
    }
}

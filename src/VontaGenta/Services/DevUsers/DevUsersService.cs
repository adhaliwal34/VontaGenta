using System.Data;
using Microsoft.AspNetCore.Identity;
using VontaGenta.Data;
using VontaGenta.Entities;

namespace VontaGenta.Services
{
    /// <summary>
    /// Creates users and their orgs for local development. It adds members without
    /// invites, so only the create-dev-users command should use it.
    /// </summary>
    public class DevUsersService(IUnitOfWork unitOfWork, UserManager<AppUser> userManager, ILogger<DevUsersService> logger)
        : IDevUsersService
    {
        private const string DefaultTimeZone = "Europe/London";

        // The sizes of aspnetusers.email and orgs.name
        private const int MaxEmailLength = 256;
        private const int MaxOrgNameLength = 255;

        /// <summary>
        /// Checks every entry before changing anything. Existing users, orgs and memberships are left as they
        /// are, and anything missing is added, so it can be run again after an error.
        /// </summary>
        public async Task<CreateDevUsersDTO> CreateDevUsers(IReadOnlyList<DevUser> devUsers, CancellationToken ct)
        {
            var dto = new CreateDevUsersDTO();
            List<Entry> entries;

            try
            {
                var timeZones = await unitOfWork.AppTimeZones.GetTimeZones(ct);
                if (timeZones.Count == 0)
                {
                    dto.AppError = "There are no time zones in the database. Check that the seed data is loaded.";
                    return dto;
                }

                entries = devUsers.Select((devUser, index) => new Entry(devUser, index + 1, timeZones)).ToList();

                var errors = await Validate(entries, ct);
                if (errors.Count > 0)
                {
                    dto.AppError = "Nothing was changed, because some entries aren't valid.";
                    dto.AppErrorList = errors;
                    return dto;
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "Error checking the dev users");
                dto.AppError = "Couldn't read the database. Check the connection string and that the schema and seed data are loaded.";
                return dto;
            }

            foreach (var entry in entries)
            {
                await CreateDevUser(entry, dto, ct);
                if (!dto.IsSuccess)
                {
                    return dto;
                }
            }

            return dto;
        }

        private async Task<List<KeyValuePair<string, string>>> Validate(List<Entry> entries, CancellationToken ct)
        {
            var errors = new List<KeyValuePair<string, string>>();
            var emails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in entries)
            {
                void AddError(string error) => errors.Add(new(entry.Label, error));

                if (entry.Email.Length == 0)
                    AddError("Email is missing.");
                else if (entry.Email.Length > MaxEmailLength)
                    AddError($"Email is longer than {MaxEmailLength} characters.");
                else if (!emails.Add(entry.Email))
                    AddError("Email is listed more than once.");

                if (entry.FirstNames.Length == 0)
                    AddError("FirstNames is missing.");

                if (entry.LastName.Length == 0)
                    AddError("LastName is missing.");

                if (entry.TimeZone == null)
                    AddError($"Unknown time zone '{entry.ZoneId}'. Use an ID from the apptimezones table, e.g. {DefaultTimeZone}.");

                if (entry.OrgName.Length > MaxOrgNameLength)
                    AddError($"Org is longer than {MaxOrgNameLength} characters.");

                if (entry.OrgName.Length == 0 && entry.Finance)
                    AddError("Finance needs an Org.");

                if (entry.Password.Length == 0)
                    AddError("Password is missing.");
                else if (entry.Email.Length > 0 && await userManager.FindByEmailAsync(entry.Email) == null)
                    await ValidateNewUser(entry, AddError);
            }

            foreach (var name in entries.Select(e => e.OrgName).Where(n => n.Length > 0).Distinct())
            {
                var orgs = await unitOfWork.Orgs.GetOrgsByName(name, ct);
                if (orgs.Count > 1)
                {
                    errors.Add(new($"Org '{name}'", $"{orgs.Count} orgs have this name. Rename or delete the others."));
                }
            }

            return errors;
        }

        // The checks CreateAsync makes, made early so that nothing has been changed if one fails
        private async Task ValidateNewUser(Entry entry, Action<string> addError)
        {
            var user = entry.ToAppUser();
            var results = new List<IdentityResult>();

            foreach (var validator in userManager.UserValidators)
                results.Add(await validator.ValidateAsync(userManager, user));

            foreach (var validator in userManager.PasswordValidators)
                results.Add(await validator.ValidateAsync(userManager, user, entry.Password));

            foreach (var error in results.SelectMany(r => r.Errors))
                addError(error.Description);
        }

        private async Task CreateDevUser(Entry entry, CreateDevUsersDTO dto, CancellationToken ct)
        {
            try
            {
                // Identity saves the user on its own connection, so this can't share the org's transaction
                var user = await userManager.FindByEmailAsync(entry.Email);
                if (user == null)
                {
                    user = entry.ToAppUser();
                    var result = await userManager.CreateAsync(user, entry.Password);
                    if (!result.Succeeded)
                    {
                        dto.AppError = $"Couldn't create user {entry.Email}.";
                        dto.AppErrorList = result.Errors
                            .Select(e => new KeyValuePair<string, string>(entry.Label, e.Description)).ToList();
                        return;
                    }
                    dto.Messages.Add($"Created user {entry.Email}.");
                }
                else
                {
                    dto.Messages.Add($"User {entry.Email} already exists.");
                }

                if (entry.OrgName.Length > 0)
                {
                    await JoinOrg(user.Id, entry, dto, ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error creating dev user {Email}", entry.Email);
                await unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = $"Error setting up {entry.Email}. Fix the cause and run the command again to carry on.";
            }
        }

        private async Task JoinOrg(string userId, Entry entry, CreateDevUsersDTO dto, CancellationToken ct)
        {
            await unitOfWork.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

            string message;
            var org = (await unitOfWork.Orgs.GetOrgsByName(entry.OrgName, ct)).SingleOrDefault();
            int orgId;

            if (org == null)
            {
                orgId = await unitOfWork.Orgs.SaveOrg(new Org { Name = entry.OrgName, AppUserID = userId }, ct);
                message = $"Created org '{entry.OrgName}' with {entry.Email} as its admin.";
            }
            else
            {
                orgId = org.ID;
                if (await unitOfWork.UserOrgs.AddMember(userId, orgId, ct) == 0)
                {
                    // Already a member, so keep any changes made in the app to their role and active org
                    await unitOfWork.RollbackAsync(CancellationToken.None);
                    return;
                }
                message = $"Added {entry.Email} to org '{entry.OrgName}'.";
            }

            if (await unitOfWork.UserOrgs.GetActiveOrg(userId, ct) == null)
            {
                await unitOfWork.UserOrgs.SetActiveOrg(userId, orgId, ct);
            }

            if (entry.Finance)
            {
                await unitOfWork.UserOrgRoles.AddRole(userId, orgId, OrgRoles.Finance, ct);
            }

            await unitOfWork.CommitAsync(ct);
            dto.Messages.Add(message);
        }

        /// <summary>A DevUser with its text trimmed, defaults filled in and time zone looked up.</summary>
        private sealed class Entry(DevUser devUser, int number, List<AppTimeZone> timeZones)
        {
            public string Email { get; } = devUser.Email?.Trim() ?? "";
            public string FirstNames { get; } = devUser.FirstNames?.Trim() ?? "";
            public string LastName { get; } = devUser.LastName?.Trim() ?? "";
            public string Password { get; } = devUser.Password ?? "";
            public string OrgName { get; } = devUser.Org?.Trim() ?? "";
            public bool Finance { get; } = devUser.Finance;
            public string ZoneId { get; } = FindZoneId(devUser);
            public AppTimeZone? TimeZone { get; } = timeZones.Find(tz =>
                string.Equals(tz.ZoneId, FindZoneId(devUser), StringComparison.OrdinalIgnoreCase));

            public string Label => Email.Length > 0 ? $"Entry {number} ({Email})" : $"Entry {number}";

            public AppUser ToAppUser() => new()
            {
                UserName = Email,
                Email = Email,
                // There may be no email set up to confirm with
                EmailConfirmed = true,
                FirstNames = FirstNames,
                LastName = LastName,
                TimeZoneId = TimeZone?.ID ?? 0,
            };

            private static string FindZoneId(DevUser devUser) =>
                string.IsNullOrWhiteSpace(devUser.TimeZone) ? DefaultTimeZone : devUser.TimeZone.Trim();
        }
    }
}

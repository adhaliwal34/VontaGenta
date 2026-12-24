using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class DevUsersServiceTests
    {
        private const string OrgName = "Dev Org";
        private const int OrgId = 7;
        private const int LondonId = 4;
        private const string ValidPassword = "Passw0rd!";

        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<UserManager<AppUser>> _userManager;
        private readonly Mock<ILogger<DevUsersService>> _logger = new();
        private readonly List<AppUser> _created = [];
        private readonly List<Org> _orgs = [];
        private readonly DevUsersService _service;

        public DevUsersServiceTests()
        {
            _userManager = new Mock<UserManager<AppUser>>(Mock.Of<IUserStore<AppUser>>(), null!, null!, null!,
                new IPasswordValidator<AppUser>[] { new PasswordValidator<AppUser>() }, null!, null!, null!, null!);
            _userManager.Setup(m => m.CreateAsync(It.IsAny<AppUser>(), It.IsAny<string>()))
                .Callback((AppUser user, string _) => _created.Add(user))
                .ReturnsAsync(IdentityResult.Success);

            _unitOfWork.Setup(u => u.AppTimeZones.GetTimeZones(It.IsAny<CancellationToken>())).ReturnsAsync(
                [new AppTimeZone { ID = 1, ZoneId = "Etc/UTC" }, new AppTimeZone { ID = LondonId, ZoneId = "Europe/London" }]);
            _unitOfWork.Setup(u => u.Orgs.GetOrgsByName(OrgName, It.IsAny<CancellationToken>())).ReturnsAsync(() => [.. _orgs]);
            _unitOfWork.Setup(u => u.Orgs.SaveOrg(It.IsAny<Org>(), It.IsAny<CancellationToken>(), null))
                .Callback((Org org, CancellationToken _, Npgsql.NpgsqlTransaction? _) =>
                    _orgs.Add(new Org { ID = OrgId, Name = org.Name, AppUserID = org.AppUserID }))
                .ReturnsAsync(OrgId);
            _unitOfWork.Setup(u => u.UserOrgs.AddMember(It.IsAny<string>(), OrgId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);
            _unitOfWork.Setup(u => u.UserOrgs.GetActiveOrg(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((Org?)null);
            _unitOfWork.Setup(u => u.UserOrgRoles.AddRole(It.IsAny<string>(), OrgId, OrgRoles.Finance, It.IsAny<CancellationToken>(), null)).ReturnsAsync(1);

            _service = new DevUsersService(_unitOfWork.Object, _userManager.Object, _logger.Object);
        }

        [Fact]
        public async Task TheFirstUserCreatesTheOrgAndTheOthersJoinIt()
        {
            var finance = User("finance@example.com");
            finance.Finance = true;

            var dto = await Create(User("admin@example.com"), finance);

            Assert.True(dto.IsSuccess);
            var (adminId, financeId) = (_created[0].Id, _created[1].Id);
            Assert.Equal(adminId, Assert.Single(_orgs).AppUserID);
            VerifyAddMember(adminId, Times.Never());
            VerifyAddMember(financeId, Times.Once());
            VerifySetActive(adminId, Times.Once());
            VerifySetActive(financeId, Times.Once());
            VerifyAddFinance(adminId, Times.Never());
            VerifyAddFinance(financeId, Times.Once());
            _unitOfWork.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Theory]
        [InlineData(null, LondonId)]
        [InlineData(" ", LondonId)]
        [InlineData("etc/utc", 1)]
        public async Task TheTimeZoneDefaultsToTheUk(string? zoneId, int expectedId)
        {
            var user = User("user@example.com");
            user.TimeZone = zoneId;

            await Create(user);

            Assert.Equal(expectedId, Assert.Single(_created).TimeZoneId);
        }

        [Fact]
        public async Task TextIsTrimmedAndTheEmailIsConfirmed()
        {
            var user = User(" user@example.com ");
            user.Org = $" {OrgName} ";

            await Create(user);

            var created = Assert.Single(_created);
            Assert.Equal("user@example.com", created.Email);
            Assert.Equal("user@example.com", created.UserName);
            Assert.True(created.EmailConfirmed);
            Assert.Equal(OrgName, Assert.Single(_orgs).Name);
        }

        [Fact]
        public async Task AUserWithoutAnOrgIsOnlyCreated()
        {
            var user = User("user@example.com");
            user.Org = null;

            var dto = await Create(user);

            Assert.True(dto.IsSuccess);
            Assert.Single(_created);
            VerifyNoTransaction();
        }

        [Fact]
        public async Task AnExistingUserStillJoinsAMissingOrg()
        {
            SetUpExistingUser("user@example.com");
            var user = User("user@example.com");
            // Only a new user's password has to pass the rules
            user.Password = "weak";

            var dto = await Create(user);

            Assert.True(dto.IsSuccess);
            Assert.Empty(_created);
            Assert.Equal("existing", Assert.Single(_orgs).AppUserID);
        }

        [Fact]
        public async Task AnExistingMembersRoleAndActiveOrgAreLeftAlone()
        {
            SetUpExistingUser("user@example.com");
            _orgs.Add(new Org { ID = OrgId, Name = OrgName });
            _unitOfWork.Setup(u => u.UserOrgs.AddMember("existing", OrgId, It.IsAny<CancellationToken>(), null)).ReturnsAsync(0);
            var user = User("user@example.com");
            user.Finance = true;

            var dto = await Create(user);

            Assert.True(dto.IsSuccess);
            VerifySetActive("existing", Times.Never());
            VerifyAddFinance("existing", Times.Never());
            _unitOfWork.Verify(u => u.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task JoiningAnOrgKeepsAnotherActiveOrg()
        {
            SetUpExistingUser("user@example.com");
            _unitOfWork.Setup(u => u.UserOrgs.GetActiveOrg("existing", It.IsAny<CancellationToken>())).ReturnsAsync(new Org { ID = 99 });

            var dto = await Create(User("user@example.com"));

            Assert.True(dto.IsSuccess);
            VerifySetActive("existing", Times.Never());
        }

        [Fact]
        public async Task EveryInvalidEntryIsReportedAndNothingIsChanged()
        {
            var weakPassword = User("weak@example.com");
            weakPassword.Password = "weak";
            var unknownZone = User("zone@example.com");
            unknownZone.TimeZone = "Mars/Olympus";
            var financeWithoutOrg = User("finance@example.com");
            financeWithoutOrg.Finance = true;
            financeWithoutOrg.Org = null;
            var longOrg = User("org@example.com");
            longOrg.Org = new string('a', 256);
            _unitOfWork.Setup(u => u.Orgs.GetOrgsByName(longOrg.Org, It.IsAny<CancellationToken>())).ReturnsAsync([]);

            var dto = await Create(User("valid@example.com"), new DevUser(), weakPassword, unknownZone, financeWithoutOrg,
                longOrg, User("VALID@example.com"));

            Assert.NotNull(dto.AppError);
            var errors = dto.AppErrorList.Select(e => $"{e.Key}: {e.Value}").ToList();
            Assert.Contains("Entry 2: Email is missing.", errors);
            Assert.Contains("Entry 2: FirstNames is missing.", errors);
            Assert.Contains("Entry 2: LastName is missing.", errors);
            Assert.Contains("Entry 2: Password is missing.", errors);
            Assert.Contains(errors, e => e.StartsWith("Entry 3 (weak@example.com): Passwords must", StringComparison.Ordinal));
            Assert.Contains(errors, e => e.StartsWith("Entry 4 (zone@example.com): Unknown time zone 'Mars/Olympus'.", StringComparison.Ordinal));
            Assert.Contains("Entry 5 (finance@example.com): Finance needs an Org.", errors);
            Assert.Contains("Entry 6 (org@example.com): Org is longer than 255 characters.", errors);
            Assert.Contains("Entry 7 (VALID@example.com): Email is listed more than once.", errors);
            Assert.DoesNotContain(errors, e => e.StartsWith("Entry 1", StringComparison.Ordinal));
            Assert.Empty(_created);
            VerifyNoTransaction();
        }

        [Fact]
        public async Task AnOrgNameSharedByTwoOrgsIsRefused()
        {
            _orgs.AddRange([new Org { ID = 1, Name = OrgName }, new Org { ID = 2, Name = OrgName }]);

            var dto = await Create(User("user@example.com"));

            Assert.Equal($"Org '{OrgName}'", Assert.Single(dto.AppErrorList).Key);
            Assert.Empty(_created);
            VerifyNoTransaction();
        }

        [Fact]
        public async Task AnErrorRollsBackAndStopsBeforeTheNextUser()
        {
            var exception = new InvalidOperationException("Database down");
            _unitOfWork.Setup(u => u.Orgs.SaveOrg(It.IsAny<Org>(), It.IsAny<CancellationToken>(), null)).ThrowsAsync(exception);

            var dto = await Create(User("first@example.com"), User("second@example.com"));

            Assert.False(dto.IsSuccess);
            Assert.DoesNotContain("Database down", dto.AppError);
            Assert.Equal(["Created user first@example.com."], dto.Messages);
            Assert.Single(_created);
            VerifyLoggedError(exception);
            _unitOfWork.Verify(u => u.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWork.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ADatabaseErrorWhileCheckingChangesNothing()
        {
            var exception = new InvalidOperationException("Database down");
            _unitOfWork.Setup(u => u.AppTimeZones.GetTimeZones(It.IsAny<CancellationToken>())).ThrowsAsync(exception);

            var dto = await Create(User("user@example.com"));

            Assert.StartsWith("Couldn't read the database.", dto.AppError, StringComparison.Ordinal);
            Assert.Empty(_created);
            VerifyLoggedError(exception);
        }

        private static DevUser User(string email) =>
            new() { Email = email, FirstNames = "Dev", LastName = "User", Password = ValidPassword, Org = OrgName };

        private Task<CreateDevUsersDTO> Create(params DevUser[] users) =>
            _service.CreateDevUsers(users, CancellationToken.None);

        private void SetUpExistingUser(string email) =>
            _userManager.Setup(m => m.FindByEmailAsync(email)).ReturnsAsync(new AppUser { Id = "existing", Email = email });

        private void VerifyAddMember(string userId, Times times) =>
            _unitOfWork.Verify(u => u.UserOrgs.AddMember(userId, OrgId, It.IsAny<CancellationToken>(), null), times);

        private void VerifySetActive(string userId, Times times) =>
            _unitOfWork.Verify(u => u.UserOrgs.SetActiveOrg(userId, OrgId, It.IsAny<CancellationToken>(), null), times);

        private void VerifyAddFinance(string userId, Times times) =>
            _unitOfWork.Verify(u => u.UserOrgRoles.AddRole(userId, OrgId, OrgRoles.Finance, It.IsAny<CancellationToken>(), null), times);

        private void VerifyNoTransaction() =>
            _unitOfWork.Verify(u => u.BeginTransactionAsync(It.IsAny<IsolationLevel>(), It.IsAny<CancellationToken>()), Times.Never);

        private void VerifyLoggedError(Exception exception) =>
            _logger.Verify(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), exception,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }
}

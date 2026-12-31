using VontaGenta.Data;
using VontaGenta.Entities;

namespace VontaGenta.DbTests
{
    /// <summary>
    /// Checks that each query that joins to aspnetusers loads the user's name. TestData calls org A's user "User A".
    /// </summary>
    public class RelatedUserTests(DatabaseFixture db)
    {
        private static readonly DateTime LongAgo = new(2000, 1, 1);
        private static readonly DateTime FarAhead = new(2100, 1, 1);

        // Each returns the users that one query loads with org A's rows
        private static readonly Dictionary<string, Func<UnitOfWork, OrgRows, CancellationToken, Task<IEnumerable<ApplicationUser?>>>> Queries = new()
        {
            ["Clients.GetClientsForOrg"] = async (uow, org, ct) => (await uow.Clients.GetClientsForOrg(org.OrgId, org.UserId, ct)).Select(c => c.User),
            ["Clients.GetClientAndRelatedFields"] = async (uow, org, ct) => [(await uow.Clients.GetClientAndRelatedFields(org.ClientId, ct))?.User],
            ["CostCategories.GetCategoriesForOrg"] = async (uow, org, ct) => (await uow.CostCategories.GetCategoriesForOrg(org.OrgId, ct)).Select(c => c.User),
            ["CostCategories.GetCategory"] = async (uow, org, ct) => [(await uow.CostCategories.GetCategory(org.CostCategoryId, ct))?.User],
            ["CostEntries.GetCostEntriesForOrg"] = async (uow, org, ct) =>
            {
                var date = (await uow.CostEntries.GetCostEntry(org.CostEntryId, ct))!.EntryDate;
                return (await uow.CostEntries.GetCostEntriesForOrg(org.OrgId, date.Year, date.Month, 1, 10, ct)).Select(c => c.User);
            },
            ["CostEntries.GetCostEntryAndRelatedFields"] = async (uow, org, ct) => [(await uow.CostEntries.GetCostEntryAndRelatedFields(org.CostEntryId, ct))?.User],
            ["Projects.GetProjectsForOrg"] = async (uow, org, ct) => (await uow.Projects.GetProjectsForOrg(org.OrgId, ct)).Select(p => p.User),
            ["Projects.GetProjectAndRelatedFields"] = async (uow, org, ct) => [(await uow.Projects.GetProjectAndRelatedFields(org.ProjectId, ct))?.User],
            ["Revenues.GetRevenuesForOrg"] = async (uow, org, ct) =>
            {
                var date = (await uow.Revenues.GetRevenue(org.RevenueId, ct))!.EntryDate;
                return (await uow.Revenues.GetRevenuesForOrg(org.OrgId, date, ct)).Select(r => r.User);
            },
            ["Revenues.GetRevenueAndRelatedFields"] = async (uow, org, ct) => [(await uow.Revenues.GetRevenueAndRelatedFields(org.RevenueId, ct))?.User],
            ["Timesheets.GetTimesheetsForOrgAndUser"] = async (uow, org, ct) =>
                (await uow.Timesheets.GetTimesheetsForOrgAndUser(org.OrgId, org.UserId, LongAgo, FarAhead, ct)).Select(t => t.User),
            ["Timesheets.GetTimesheetAndRelatedFields"] = async (uow, org, ct) => [(await uow.Timesheets.GetTimesheetAndRelatedFields(org.TimesheetId, ct))?.User],
            ["Orgs.GetOrgs"] = async (uow, org, ct) => (await uow.Orgs.GetOrgs(org.UserId, ct)).Select(o => o.User),
            ["Orgs.GetOrgAndRelatedFields"] = async (uow, org, ct) =>
            {
                var loaded = await uow.Orgs.GetOrgAndRelatedFields(org.OrgId, org.UserId, ct);
                return [loaded?.User, loaded?.Admin];
            },
            ["UserOrgs.GetUsersInOrg"] = async (uow, org, ct) => (await uow.UserOrgs.GetUsersInOrg(org.OrgId, ct)).Select(m => m.User),
            ["UserOrgs.GetActiveOrg"] = async (uow, org, ct) => [(await uow.UserOrgs.GetActiveOrg(org.UserId, ct))?.User],
        };

        public static TheoryData<string> QueryNames => [.. Queries.Keys];

        [Theory]
        [MemberData(nameof(QueryNames))]
        public async Task TheQueryLoadsTheUsersName(string query)
        {
            await using var uow = db.CreateUnitOfWork();
            var ct = TestContext.Current.CancellationToken;
            await uow.BeginTransactionAsync(db.Data.OrgA.OrgId, ct: ct);

            var users = (await Queries[query](uow, db.Data.OrgA, ct)).ToList();

            Assert.NotEmpty(users);
            Assert.All(users, user => Assert.Equal((db.Data.OrgA.UserId, "User A"), (user?.Id, user?.Name)));
        }

        [Fact]
        public async Task GetUsersInOrgLoadsEmailAddresses()
        {
            await using var uow = db.CreateUnitOfWork();

            var member = Assert.Single(await uow.UserOrgs.GetUsersInOrg(db.Data.OrgA.OrgId, TestContext.Current.CancellationToken));

            Assert.Equal("user-a@vontagenta.test", member.User.Email);
        }

        [Fact]
        public async Task InvitesLoadTheOrgAndItsCreatorsName()
        {
            await using var uow = db.CreateUnitOfWork();
            var ct = TestContext.Current.CancellationToken;
            var (org, invitedUserId) = (db.Data.OrgA, db.Data.OrgB.UserId);
            await uow.BeginTransactionAsync(ct: ct);
            await uow.OrgInvites.SaveOrgInvites([new OrgInvite { OrgID = org.OrgId, ToUserID = invitedUserId }], ct);

            var listed = Assert.Single(await uow.OrgInvites.GetAllInvitesToUser(invitedUserId, ct));
            var loaded = await uow.OrgInvites.GetOrgInvite(listed.ID, invitedUserId, ct);

            Assert.All([listed, loaded], invite =>
            {
                Assert.Equal((org.OrgId, invitedUserId), (invite?.OrgID, invite?.ToUserID));
                Assert.Equal((org.OrgId, "Org a"), (invite?.Org.ID, invite?.Org.Name));
                Assert.Equal((org.UserId, "User A"), (invite?.Org.User.Id, invite?.Org.User.Name));
            });
        }
    }
}

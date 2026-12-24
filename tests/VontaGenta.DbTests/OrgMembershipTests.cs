using VontaGenta.Data;
using VontaGenta.Entities;

namespace VontaGenta.DbTests
{
    /// <summary>
    /// Checks finding orgs by name and adding members to them. Changes are made
    /// inside a transaction that's rolled back when the unit of work is disposed.
    /// </summary>
    public class OrgMembershipTests(DatabaseFixture db)
    {
        [Fact]
        public async Task GetOrgsByNameReturnsEveryOrgWithExactlyThatName()
        {
            await using var uow = await BeginAsync();
            var ct = TestContext.Current.CancellationToken;
            var name = $"Org {Guid.NewGuid()}";
            var firstId = await uow.Orgs.SaveOrg(new Org { Name = name, AppUserID = db.Data.OrgA.UserId }, ct);
            var secondId = await uow.Orgs.SaveOrg(new Org { Name = name, AppUserID = db.Data.OrgB.UserId }, ct);
            await uow.Orgs.SaveOrg(new Org { Name = name + " 2", AppUserID = db.Data.OrgA.UserId }, ct);

            var orgs = await uow.Orgs.GetOrgsByName(name, ct);

            Assert.Equal([firstId, secondId], orgs.Select(o => o.ID).Order());
            Assert.Empty(await uow.Orgs.GetOrgsByName(name.ToUpperInvariant(), ct));
        }

        [Fact]
        public async Task AddMemberAddsTheUserOnceWithoutChangingTheirActiveOrg()
        {
            await using var uow = await BeginAsync();
            var ct = TestContext.Current.CancellationToken;
            var (userId, orgId) = (db.Data.OrgA.UserId, db.Data.OrgB.OrgId);

            Assert.Equal(1, await uow.UserOrgs.AddMember(userId, orgId, ct));
            Assert.Equal(0, await uow.UserOrgs.AddMember(userId, orgId, ct));

            Assert.Single(await uow.UserOrgs.GetUsersInOrg(orgId, ct), m => m.AppUserID == userId);
            Assert.Equal(db.Data.OrgA.OrgId, (await uow.UserOrgs.GetActiveOrg(userId, ct))?.ID);
        }

        private async Task<UnitOfWork> BeginAsync()
        {
            var uow = db.CreateUnitOfWork();
            await uow.BeginTransactionAsync(ct: TestContext.Current.CancellationToken);
            return uow;
        }
    }
}

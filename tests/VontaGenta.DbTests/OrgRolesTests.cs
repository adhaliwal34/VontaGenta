using VontaGenta.Data;
using VontaGenta.Entities;

namespace VontaGenta.DbTests
{
    /// <summary>
    /// Checks the roles members hold in an org. Org A's user is made a member of
    /// org B, which has its own admin, inside a transaction that's rolled back.
    /// </summary>
    public class OrgRolesTests(DatabaseFixture db)
    {
        private const string Role = OrgRoles.Finance;

        [Fact]
        public async Task AMemberHasTheRoleOnlyInTheOrgItWasAddedIn()
        {
            await using var uow = await BeginWithMemberAsync();
            var ct = TestContext.Current.CancellationToken;
            var (memberId, orgId) = (db.Data.OrgA.UserId, db.Data.OrgB.OrgId);
            var otherOrgId = await AddOrgWithMemberAsync(uow, db.Data.OrgB.UserId, memberId);

            Assert.False(await uow.UserOrgRoles.HasRoleOrIsAdmin(memberId, orgId, Role, ct));

            Assert.Equal(1, await uow.UserOrgRoles.AddRole(memberId, orgId, Role, ct));

            Assert.True(await uow.UserOrgRoles.HasRoleOrIsAdmin(memberId, orgId, Role, ct));
            Assert.False(await uow.UserOrgRoles.HasRoleOrIsAdmin(memberId, otherOrgId, Role, ct));
            Assert.Equal([memberId], await uow.UserOrgRoles.GetUserIdsWithRole(orgId, Role, ct));
            Assert.Empty(await uow.UserOrgRoles.GetUserIdsWithRole(otherOrgId, Role, ct));

            Assert.Equal(1, await uow.UserOrgRoles.RemoveRole(memberId, orgId, Role, ct));

            Assert.False(await uow.UserOrgRoles.HasRoleOrIsAdmin(memberId, orgId, Role, ct));
        }

        [Fact]
        public async Task TheAdminHasTheRightsOfARoleWithoutHoldingIt()
        {
            await using var uow = await BeginWithMemberAsync();
            var ct = TestContext.Current.CancellationToken;

            Assert.True(await uow.UserOrgRoles.HasRoleOrIsAdmin(db.Data.OrgB.UserId, db.Data.OrgB.OrgId, Role, ct));
            Assert.Empty(await uow.UserOrgRoles.GetUserIdsWithRole(db.Data.OrgB.OrgId, Role, ct));
        }

        [Fact]
        public async Task AddingARoleTwiceChangesNothing()
        {
            await using var uow = await BeginWithMemberAsync();
            var ct = TestContext.Current.CancellationToken;
            var (memberId, orgId) = (db.Data.OrgA.UserId, db.Data.OrgB.OrgId);

            await uow.UserOrgRoles.AddRole(memberId, orgId, Role, ct);

            Assert.Equal(0, await uow.UserOrgRoles.AddRole(memberId, orgId, Role, ct));
            Assert.Equal([memberId], await uow.UserOrgRoles.GetUserIdsWithRole(orgId, Role, ct));
        }

        [Fact]
        public async Task LeavingTheOrgRemovesTheRole()
        {
            await using var uow = await BeginWithMemberAsync();
            var ct = TestContext.Current.CancellationToken;
            var (memberId, orgId) = (db.Data.OrgA.UserId, db.Data.OrgB.OrgId);
            await uow.UserOrgRoles.AddRole(memberId, orgId, Role, ct);

            await uow.UserOrgs.LeaveOrg(memberId, orgId, ct);

            Assert.Empty(await uow.UserOrgRoles.GetUserIdsWithRole(orgId, Role, ct));
        }

        [Fact]
        public async Task DeletingTheOrgRemovesItsRoles()
        {
            await using var uow = await BeginWithMemberAsync();
            var ct = TestContext.Current.CancellationToken;
            var (memberId, adminId) = (db.Data.OrgA.UserId, db.Data.OrgB.UserId);
            var orgId = await AddOrgWithMemberAsync(uow, adminId, memberId);
            await uow.UserOrgRoles.AddRole(memberId, orgId, Role, ct);

            Assert.Equal(1, await uow.Orgs.DeleteOrg(new Org { ID = orgId }, adminId, ct));

            Assert.Empty(await uow.UserOrgRoles.GetUserIdsWithRole(orgId, Role, ct));
        }

        [Fact]
        public async Task SomeoneOutsideTheOrgCantHoldARole()
        {
            await using var uow = db.CreateUnitOfWork();
            var ct = TestContext.Current.CancellationToken;

            var ex = await Assert.ThrowsAsync<PostgresException>(() =>
                uow.UserOrgRoles.AddRole(db.Data.OrgA.UserId, db.Data.OrgB.OrgId, Role, ct));

            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ex.SqlState);
        }

        [Fact]
        public async Task AnUnknownRoleIsRejected()
        {
            await using var uow = db.CreateUnitOfWork();
            var ct = TestContext.Current.CancellationToken;

            var ex = await Assert.ThrowsAsync<PostgresException>(() =>
                uow.UserOrgRoles.AddRole(db.Data.OrgA.UserId, db.Data.OrgA.OrgId, "Finance", ct));

            Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
        }

        // Disposing the unit of work rolls the transaction back
        private async Task<UnitOfWork> BeginWithMemberAsync()
        {
            var uow = db.CreateUnitOfWork();
            await uow.BeginTransactionAsync(ct: TestContext.Current.CancellationToken);
            await AddMemberAsync(uow, db.Data.OrgA.UserId, db.Data.OrgB.OrgId);
            return uow;
        }

        private static Task AddMemberAsync(UnitOfWork uow, string userId, int orgId) =>
            uow.Connection.ExecuteAsync(
                "INSERT INTO userorgs (appuserid, orgid) VALUES (@UserId, @OrgId)",
                new { UserId = userId, OrgId = orgId }, uow.Transaction);

        private static async Task<int> AddOrgWithMemberAsync(UnitOfWork uow, string adminId, string memberId)
        {
            var orgId = await uow.Connection.ExecuteScalarAsync<int>(
                "INSERT INTO orgs (name, appuserid, adminuserid) VALUES ('Another org', @AdminId, @AdminId) RETURNING id",
                new { AdminId = adminId }, uow.Transaction);
            await AddMemberAsync(uow, adminId, orgId);
            await AddMemberAsync(uow, memberId, orgId);
            return orgId;
        }
    }
}

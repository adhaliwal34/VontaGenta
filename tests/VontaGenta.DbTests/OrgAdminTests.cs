using VontaGenta.Data;
using VontaGenta.Entities;

namespace VontaGenta.DbTests
{
    /// <summary>
    /// Checks that every org has an admin who is one of its members. The database
    /// checks membership when a transaction commits.
    /// </summary>
    public class OrgAdminTests(DatabaseFixture db)
    {
        [Fact]
        public async Task CreatingAnOrgMakesTheCreatorItsAdminAndAMember()
        {
            await using var uow = db.CreateUnitOfWork();
            var ct = TestContext.Current.CancellationToken;
            var userId = db.Data.OrgA.UserId;

            var org = await CreateOrgAsync(uow, userId, ct);

            Assert.Equal(userId, org.AppUserID);
            Assert.Equal(userId, org.AdminUserID);
            Assert.Single(await uow.UserOrgs.GetUsersInOrg(org.ID, ct), m => m.AppUserID == userId);
        }

        [Fact]
        public async Task AnOrgCanBeDeletedWithItsAdminsMembership()
        {
            await using var uow = db.CreateUnitOfWork();
            var ct = TestContext.Current.CancellationToken;
            var userId = db.Data.OrgA.UserId;
            var org = await CreateOrgAsync(uow, userId, ct);

            await uow.BeginTransactionAsync(ct: ct);
            var affectedRows = await uow.Orgs.DeleteOrg(org, userId, ct);
            await uow.CommitAsync(ct);

            Assert.Equal(1, affectedRows);
            Assert.Null(await uow.Orgs.GetOrg(org.ID, userId, ct));
        }

        [Fact]
        public async Task TheAdminCanHandOverToAnotherMemberOnlyOnce()
        {
            await using var uow = db.CreateUnitOfWork();
            var ct = TestContext.Current.CancellationToken;
            var adminId = db.Data.OrgA.UserId;
            var memberId = db.Data.OrgB.UserId;
            var org = await CreateOrgAsync(uow, adminId, ct);
            await uow.Connection.ExecuteAsync(
                "INSERT INTO userorgs (appuserid, orgid) VALUES (@MemberId, @OrgId)", new { MemberId = memberId, OrgId = org.ID });

            await uow.BeginTransactionAsync(ct: ct);
            var firstAffectedRows = await uow.Orgs.ChangeAdmin(org.ID, memberId, adminId, ct);
            await uow.CommitAsync(ct);

            await uow.BeginTransactionAsync(ct: ct);
            var secondAffectedRows = await uow.Orgs.ChangeAdmin(org.ID, memberId, adminId, ct);
            await uow.CommitAsync(ct);

            var stored = await uow.Orgs.GetOrg(org.ID, adminId, ct);
            Assert.Equal(1, firstAffectedRows);
            Assert.Equal(0, secondAffectedRows);
            Assert.Equal(memberId, stored?.AdminUserID);
            Assert.Equal(adminId, stored?.AppUserID);
        }

        [Fact]
        public async Task TheAdminCantBeSomeoneOutsideTheOrg()
        {
            await AssertRejectedAtCommitAsync(
                "UPDATE orgs SET adminuserid = @OtherUserId WHERE id = @OrgId",
                new { OtherUserId = db.Data?.OrgB.UserId, db.Data?.OrgA.OrgId });
        }

        [Fact]
        public async Task TheAdminsMembershipCantBeDeleted()
        {
            await AssertRejectedAtCommitAsync(
                "DELETE FROM userorgs WHERE appuserid = @UserId AND orgid = @OrgId",
                new { db.Data?.OrgA.UserId, db.Data?.OrgA.OrgId });
        }

        [Fact]
        public async Task AnOrgCantBeLeftWithoutAnAdmin()
        {
            await using var conn = await db.OpenAppConnectionAsync();

            var ex = await Assert.ThrowsAsync<PostgresException>(() =>
                conn.ExecuteAsync("UPDATE orgs SET adminuserid = NULL WHERE id = @OrgId", new { db.Data.OrgA.OrgId }));

            Assert.Equal(PostgresErrorCodes.NotNullViolation, ex.SqlState);
        }

        /// <summary>Runs SQL that changes one row, and checks that the commit fails on the admin foreign key.</summary>
        private async Task AssertRejectedAtCommitAsync(string sql, object parameters)
        {
            await using var conn = await db.OpenAppConnectionAsync();
            var ct = TestContext.Current.CancellationToken;
            await using var tx = await conn.BeginTransactionAsync(ct);

            Assert.Equal(1, await conn.ExecuteAsync(sql, parameters, tx));

            var ex = await Assert.ThrowsAsync<PostgresException>(() => tx.CommitAsync(ct));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ex.SqlState);
            Assert.Equal("fk_orgs_userorgs_adminuserid_id", ex.ConstraintName);
        }

        private static async Task<Org> CreateOrgAsync(UnitOfWork uow, string userId, CancellationToken ct)
        {
            var name = $"Org {Guid.NewGuid()}";

            await uow.BeginTransactionAsync(ct: ct);
            var orgId = await uow.Orgs.SaveOrg(new Org { Name = name, AppUserID = userId }, ct);
            await uow.CommitAsync(ct);

            var org = Assert.Single(await uow.Orgs.GetOrgs(userId, ct), o => o.Name == name);
            Assert.Equal(org.ID, orgId);
            return org;
        }
    }
}

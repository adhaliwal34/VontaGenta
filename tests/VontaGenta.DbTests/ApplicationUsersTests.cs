namespace VontaGenta.DbTests
{
    /// <summary>Checks the SQL that looks up users. TestData names them user-a@ and user-b@vontagenta.test.</summary>
    public class ApplicationUsersTests(DatabaseFixture db)
    {
        [Fact]
        public async Task GetAppUserAndRelatedFieldsLoadsTheUserWithTheirTimeZone()
        {
            await using var uow = db.CreateUnitOfWork();

            var user = await uow.ApplicationUsers.GetAppUserAndRelatedFields(db.Data.OrgA.UserId, TestContext.Current.CancellationToken);

            Assert.Equal(db.Data.OrgA.UserId, user?.Id);
            Assert.Equal(user?.TimeZoneId, user?.TimeZone.ID);
            Assert.False(string.IsNullOrEmpty(user?.TimeZone.ZoneId));
        }

        [Fact]
        public async Task GetAppUserAndRelatedFieldsReturnsNullForAMissingUser()
        {
            await using var uow = db.CreateUnitOfWork();

            Assert.Null(await uow.ApplicationUsers.GetAppUserAndRelatedFields("nobody", TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task GetUserIdsByEmailsFindsEachUserOnceIgnoringCaseAndSpaces()
        {
            await using var uow = db.CreateUnitOfWork();

            var ids = await uow.ApplicationUsers.GetUserIdsByEmails(
                ["user-a@vontagenta.test", " USER-A@vontagenta.test ", "User-B@VontaGenta.test", "nobody@vontagenta.test", ""],
                TestContext.Current.CancellationToken);

            Assert.Equal(new[] { db.Data.OrgA.UserId, db.Data.OrgB.UserId }.Order(), ids.Order());
        }
    }
}

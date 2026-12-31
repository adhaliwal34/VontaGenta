namespace VontaGenta.DbTests
{
    /// <summary>Checks the SQL that looks up users. TestData names them user-a@ and user-b@vontagenta.test.</summary>
    public class ApplicationUsersTests(DatabaseFixture db)
    {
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

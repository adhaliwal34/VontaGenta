using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using VontaGenta.Data;

namespace VontaGenta.DbTests
{
    /// <summary>
    /// Checks how app.orgid is set and cleared: by UnitOfWork, and across
    /// transactions on a pooled connection.
    /// </summary>
    public class OrgContextTests(DatabaseFixture db)
    {
        private const string CurrentOrgSql = "SELECT current_setting('app.orgid', true)";

        [Fact]
        public async Task UnitOfWorkSetsTheOrgForTheTransaction()
        {
            await using var uow = CreateUnitOfWork();
            var ct = TestContext.Current.CancellationToken;

            await uow.BeginTransactionAsync(db.Data.OrgA.OrgId, ct: ct);
            var setting = await uow.Connection.ExecuteScalarAsync<string>(CurrentOrgSql, transaction: uow.Transaction);
            var clientOrgIds = await uow.Connection.QueryAsync<int>(
                "SELECT DISTINCT orgid FROM clients", transaction: uow.Transaction);
            await uow.RollbackAsync(CancellationToken.None);

            Assert.Equal(db.Data.OrgA.OrgId.ToString(System.Globalization.CultureInfo.InvariantCulture), setting);
            Assert.Equal([db.Data.OrgA.OrgId], clientOrgIds);
        }

        [Fact]
        public async Task UnitOfWorkOrgDoesntCarryIntoItsNextTransaction()
        {
            await using var uow = CreateUnitOfWork();
            var ct = TestContext.Current.CancellationToken;

            await uow.BeginTransactionAsync(db.Data.OrgA.OrgId, ct: ct);
            await uow.CommitAsync(ct);

            await uow.BeginTransactionAsync(ct: ct);
            var setting = await uow.Connection.ExecuteScalarAsync<string>(CurrentOrgSql, transaction: uow.Transaction);
            var clientCount = await uow.Connection.ExecuteScalarAsync<long>(
                "SELECT count(*) FROM clients", transaction: uow.Transaction);
            await uow.RollbackAsync(CancellationToken.None);

            Assert.True(string.IsNullOrEmpty(setting), $"app.orgid was '{setting}' in the next transaction.");
            Assert.Equal(0, clientCount);
        }

        [Fact]
        public async Task OrgDoesntLeakToTheNextUserOfAPooledConnection()
        {
            // A pool of its own, so tests running in parallel can't take the connection in between
            const string pool = nameof(OrgDoesntLeakToTheNextUserOfAPooledConnection);
            int firstPid;
            await using (var conn = await db.OpenAppConnectionAsync(pool))
            {
                firstPid = conn.ProcessID;
                await using var tx = await RlsPolicyTests.BeginAsOrgAsync(conn, db.Data.OrgA.OrgId);
                await tx.CommitAsync(TestContext.Current.CancellationToken);
            }

            await using var reused = await db.OpenAppConnectionAsync(pool);
            // Only meaningful if the pool handed back the same server session
            Assert.Equal(firstPid, reused.ProcessID);

            var setting = await reused.ExecuteScalarAsync<string>(CurrentOrgSql);
            var clientCount = await reused.ExecuteScalarAsync<long>("SELECT count(*) FROM clients");

            Assert.True(string.IsNullOrEmpty(setting), $"app.orgid was '{setting}' on the reused connection.");
            Assert.Equal(0, clientCount);
        }

        private UnitOfWork CreateUnitOfWork()
        {
            db.SkipIfNotConfigured();
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:ApplicationDbContext"] = db.AppConnectionString,
                })
                .Build();
            return new UnitOfWork(config, NullLoggerFactory.Instance);
        }
    }
}

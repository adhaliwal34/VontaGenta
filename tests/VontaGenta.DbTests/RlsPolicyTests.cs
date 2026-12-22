using System.Data;

namespace VontaGenta.DbTests
{
    /// <summary>
    /// Checks the org_member policy on each RLS table, connected as the app role.
    /// Each test runs as org A in a transaction that's rolled back, so the shared
    /// test data doesn't change.
    /// </summary>
    public class RlsPolicyTests(DatabaseFixture db)
    {
        private const string InsufficientPrivilege = "42501";

        private TestData Data => db.Data;

        [Theory]
        [MemberData(nameof(RlsTables.Names), MemberType = typeof(RlsTables))]
        public async Task SeesOnlyTheActiveOrgsRows(string table)
        {
            await using var conn = await db.OpenAppConnectionAsync();
            await using var tx = await BeginAsOrgAsync(conn, Data.OrgA.OrgId);

            var orgIds = await conn.QueryAsync<int>($"SELECT DISTINCT orgid FROM {table}", transaction: tx);

            Assert.Equal([Data.OrgA.OrgId], orgIds);
        }

        [Theory]
        [MemberData(nameof(RlsTables.Names), MemberType = typeof(RlsTables))]
        public async Task CantReadAnotherOrgsRowById(string table)
        {
            await using var conn = await db.OpenAppConnectionAsync();
            await using var tx = await BeginAsOrgAsync(conn, Data.OrgA.OrgId);

            var count = await conn.ExecuteScalarAsync<long>(
                $"SELECT count(*) FROM {table} WHERE id = @Id", new { Id = Data.OrgB.RowId(table) }, tx);

            Assert.Equal(0, count);
        }

        [Theory]
        [MemberData(nameof(RlsTables.Names), MemberType = typeof(RlsTables))]
        public async Task SeesNothingWhenNoOrgIsSet(string table)
        {
            await using var conn = await db.OpenAppConnectionAsync();
            await using var tx = await conn.BeginTransactionAsync(TestContext.Current.CancellationToken);

            var count = await conn.ExecuteScalarAsync<long>($"SELECT count(*) FROM {table}", transaction: tx);

            Assert.Equal(0, count);
        }

        [Theory]
        [MemberData(nameof(RlsTables.Names), MemberType = typeof(RlsTables))]
        public async Task SeesNothingWhenOrgIsEmpty(string table)
        {
            await using var conn = await db.OpenAppConnectionAsync();
            await using var tx = await conn.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await conn.ExecuteAsync("SELECT set_config('app.orgid', '', true)", transaction: tx);

            var count = await conn.ExecuteScalarAsync<long>($"SELECT count(*) FROM {table}", transaction: tx);

            Assert.Equal(0, count);
        }

        [Theory]
        [MemberData(nameof(RlsTables.Names), MemberType = typeof(RlsTables))]
        public async Task CantUpdateAnotherOrgsRow(string table)
        {
            await using var conn = await db.OpenAppConnectionAsync();
            await using var tx = await BeginAsOrgAsync(conn, Data.OrgA.OrgId);

            var affected = await conn.ExecuteAsync(
                $"UPDATE {table} SET name = 'changed' WHERE id = @Id", new { Id = Data.OrgB.RowId(table) }, tx);

            Assert.Equal(0, affected);
        }

        [Theory]
        [MemberData(nameof(RlsTables.Names), MemberType = typeof(RlsTables))]
        public async Task CantDeleteAnotherOrgsRow(string table)
        {
            await using var conn = await db.OpenAppConnectionAsync();
            await using var tx = await BeginAsOrgAsync(conn, Data.OrgA.OrgId);

            var affected = await conn.ExecuteAsync(
                $"DELETE FROM {table} WHERE id = @Id", new { Id = Data.OrgB.RowId(table) }, tx);

            Assert.Equal(0, affected);
        }

        [Theory]
        [MemberData(nameof(RlsTables.Names), MemberType = typeof(RlsTables))]
        public async Task CanInsertRowForTheActiveOrg(string table)
        {
            // The control for CantInsertRowForAnotherOrg: a missing grant would
            // also fail with 42501, so check that the same insert works for org A.
            await using var conn = await db.OpenAppConnectionAsync();
            await using var tx = await BeginAsOrgAsync(conn, Data.OrgA.OrgId);

            var affected = await conn.ExecuteAsync(RlsTables.InsertSql[table], InsertParams(Data.OrgA), tx);

            Assert.Equal(1, affected);
        }

        [Theory]
        [MemberData(nameof(RlsTables.Names), MemberType = typeof(RlsTables))]
        public async Task CantInsertRowForAnotherOrg(string table)
        {
            await using var conn = await db.OpenAppConnectionAsync();
            await using var tx = await BeginAsOrgAsync(conn, Data.OrgA.OrgId);

            // Org B's own IDs, so foreign keys are satisfied and only the policy can refuse it
            var error = await Assert.ThrowsAsync<PostgresException>(() =>
                conn.ExecuteAsync(RlsTables.InsertSql[table], InsertParams(Data.OrgB), tx));

            AssertRlsViolation(error);
        }

        [Theory]
        [MemberData(nameof(RlsTables.Names), MemberType = typeof(RlsTables))]
        public async Task CantMoveRowToAnotherOrg(string table)
        {
            await using var conn = await db.OpenAppConnectionAsync();
            await using var tx = await BeginAsOrgAsync(conn, Data.OrgA.OrgId);

            var error = await Assert.ThrowsAsync<PostgresException>(() =>
                conn.ExecuteAsync($"UPDATE {table} SET orgid = @OrgB WHERE id = @Id",
                    new { OrgB = Data.OrgB.OrgId, Id = Data.OrgA.RowId(table) }, tx));

            AssertRlsViolation(error);
        }

        [Fact]
        public async Task ProjectCantUseAnotherOrgsClient()
        {
            // The composite FK (clientid, orgid) -> clients (id, orgid), not the policy, stops this
            await using var conn = await db.OpenAppConnectionAsync();
            await using var tx = await BeginAsOrgAsync(conn, Data.OrgA.OrgId);

            var error = await Assert.ThrowsAsync<PostgresException>(() =>
                conn.ExecuteAsync(RlsTables.InsertSql["projects"],
                    new { Data.OrgA.OrgId, Data.OrgA.UserId, Data.OrgB.ClientId }, tx));

            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
        }

        private static object InsertParams(OrgRows org) => new { org.OrgId, org.UserId, org.ClientId };

        private static void AssertRlsViolation(PostgresException error)
        {
            Assert.Equal(InsufficientPrivilege, error.SqlState);
            Assert.Contains("row-level security", error.MessageText, StringComparison.Ordinal);
        }

        internal static async Task<NpgsqlTransaction> BeginAsOrgAsync(NpgsqlConnection conn, int orgId)
        {
            var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, TestContext.Current.CancellationToken);
            await conn.ExecuteAsync("SELECT set_config('app.orgid', @OrgId::text, true)", new { OrgId = orgId }, tx);
            return tx;
        }
    }
}

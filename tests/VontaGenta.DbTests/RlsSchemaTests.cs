namespace VontaGenta.DbTests
{
    /// <summary>
    /// Checks the schema against the list of tested tables, so a table can't get
    /// row level security, or an orgid column, without tests.
    /// </summary>
    public class RlsSchemaTests(DatabaseFixture db)
    {
        /// <summary>
        /// Tables with an orgid column that deliberately have no row level
        /// security. They hold org membership and roles, which are used to work out the
        /// active org and what the user can do in it.
        /// </summary>
        private static readonly string[] OrgIdTablesWithoutRls = ["orginvites", "userorgroles", "userorgs"];

        [Fact]
        public async Task EveryRlsTableIsTested()
        {
            await using var conn = await db.OpenAdminConnectionAsync();

            var rlsTables = await conn.QueryAsync<string>(
                """
                SELECT c.relname FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = 'public' AND c.relkind = 'r' AND c.relrowsecurity
                ORDER BY c.relname
                """);

            Assert.Equal(RlsTables.InsertSql.Keys.Order(), rlsTables);
        }

        [Fact]
        public async Task EveryTableWithOrgIdHasRls()
        {
            await using var conn = await db.OpenAdminConnectionAsync();

            var orgIdTables = await conn.QueryAsync<string>(
                """
                SELECT table_name FROM information_schema.columns
                WHERE table_schema = 'public' AND column_name = 'orgid'
                ORDER BY table_name
                """);

            Assert.Equal(
                RlsTables.InsertSql.Keys.Concat(OrgIdTablesWithoutRls).Order(),
                orgIdTables.Order());
        }

        [Theory]
        [MemberData(nameof(RlsTables.Names), MemberType = typeof(RlsTables))]
        public async Task TableHasOneOrgMemberPolicyForAllCommands(string table)
        {
            await using var conn = await db.OpenAdminConnectionAsync();

            var policies = (await conn.QueryAsync<(string Name, string Cmd, string Qual)>(
                "SELECT policyname, cmd, qual FROM pg_policies WHERE schemaname = 'public' AND tablename = @Table",
                new { Table = table })).ToList();

            var policy = Assert.Single(policies);
            Assert.Equal("org_member", policy.Name);
            Assert.Equal("ALL", policy.Cmd);
            Assert.Contains("app.orgid", policy.Qual, StringComparison.Ordinal);
        }
    }
}

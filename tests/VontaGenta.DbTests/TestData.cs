namespace VontaGenta.DbTests
{
    /// <summary>The rows one org owns in the test database.</summary>
    public sealed record OrgRows(int OrgId, string UserId, int ClientId, int CostCategoryId, int ProjectId, int CostEntryId, int RevenueId, int TimesheetId)
    {
        /// <summary>The ID of this org's row in an RLS table.</summary>
        public int RowId(string table) => table switch
        {
            "clients" => ClientId,
            "costcategories" => CostCategoryId,
            "costentries" => CostEntryId,
            "projects" => ProjectId,
            "revenues" => RevenueId,
            "timesheets" => TimesheetId,
            _ => throw new ArgumentException($"No test row for table {table}. Add one to TestData.", nameof(table)),
        };
    }

    /// <summary>
    /// Two orgs, each with its own user and one row in every RLS table. The tests
    /// work as org A and check that org B's rows are out of reach.
    /// </summary>
    public sealed record TestData(OrgRows OrgA, OrgRows OrgB)
    {
        /// <summary>Inserts the data. The connection must be the superuser's, which bypasses row level security.</summary>
        public static async Task<TestData> InsertAsync(NpgsqlConnection adminConn)
        {
            await using var tx = await adminConn.BeginTransactionAsync();
            var orgA = await InsertOrgAsync(adminConn, tx, "a");
            var orgB = await InsertOrgAsync(adminConn, tx, "b");
            await tx.CommitAsync();
            return new TestData(orgA, orgB);
        }

        private static async Task<OrgRows> InsertOrgAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string name)
        {
            var userId = Guid.NewGuid().ToString();
            await conn.ExecuteAsync(
                """
                INSERT INTO aspnetusers (id, firstnames, lastname, username, normalizedusername, email, normalizedemail,
                    emailconfirmed, phonenumberconfirmed, twofactorenabled, lockoutenabled, accessfailedcount)
                VALUES (@UserId, 'User', upper(@Name), @Email, upper(@Email), @Email, upper(@Email), true, false, false, false, 0)
                """,
                new { UserId = userId, Name = name, Email = $"user-{name}@vontagenta.test" }, tx);

            var orgId = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO orgs (name, appuserid, adminuserid) VALUES (@Name, @UserId, @UserId) RETURNING id",
                new { Name = $"Org {name}", UserId = userId }, tx);

            await conn.ExecuteAsync(
                "INSERT INTO userorgs (appuserid, orgid, isactive) VALUES (@UserId, @OrgId, true)",
                new { UserId = userId, OrgId = orgId }, tx);

            var p = new { Name = $"Org {name} row", UserId = userId, OrgId = orgId };

            var clientId = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO clients (name, appuserid, orgid) VALUES (@Name, @UserId, @OrgId) RETURNING id", p, tx);

            var costCategoryId = await conn.ExecuteScalarAsync<int>(
                "INSERT INTO costcategories (name, appuserid, orgid) VALUES (@Name, @UserId, @OrgId) RETURNING id", p, tx);

            var projectId = await conn.ExecuteScalarAsync<int>(
                """
                INSERT INTO projects (name, startdate, enddate, appuserid, clientid, orgid)
                VALUES (@Name, now(), now(), @UserId, @ClientId, @OrgId) RETURNING id
                """,
                new { p.Name, p.UserId, p.OrgId, ClientId = clientId }, tx);

            var costEntryId = await conn.ExecuteScalarAsync<int>(
                """
                INSERT INTO costentries (entrydate, name, categoryid, amount, currencyid, appuserid, projectid, orgid)
                VALUES (now(), @Name, @CostCategoryId, 1.00, (SELECT min(id) FROM currencies), @UserId, @ProjectId, @OrgId)
                RETURNING id
                """,
                new { p.Name, p.UserId, p.OrgId, CostCategoryId = costCategoryId, ProjectId = projectId }, tx);

            var revenueId = await conn.ExecuteScalarAsync<int>(
                """
                INSERT INTO revenues (entrydate, amount, currencyid, appuserid, projectid, orgid)
                VALUES (now(), 1.00, (SELECT min(id) FROM currencies), @UserId, @ProjectId, @OrgId)
                RETURNING id
                """,
                new { p.UserId, p.OrgId, ProjectId = projectId }, tx);

            var timesheetId = await conn.ExecuteScalarAsync<int>(
                """
                INSERT INTO timesheets (name, datetimestart, appuserid, projectid, orgid)
                VALUES (@Name, now(), @UserId, @ProjectId, @OrgId)
                RETURNING id
                """,
                new { p.Name, p.UserId, p.OrgId, ProjectId = projectId }, tx);

            return new OrgRows(orgId, userId, clientId, costCategoryId, projectId, costEntryId, revenueId, timesheetId);
        }
    }
}

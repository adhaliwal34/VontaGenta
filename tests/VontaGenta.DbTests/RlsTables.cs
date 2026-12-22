namespace VontaGenta.DbTests
{
    /// <summary>
    /// The tables with row level security, and how to insert a row into each.
    ///
    /// When a feature gets row level security, add its table here and its test
    /// row to <see cref="TestData"/>. RlsSchemaTests fails until both are done.
    /// </summary>
    public static class RlsTables
    {
        /// <summary>
        /// INSERT statements for one row. They take @OrgId and @UserId, plus @ClientId,
        /// @ProjectId and @CostCategoryId for rows in the same org, for the composite FKs
        /// (projects to clients, costentries to projects and costcategories, revenues and
        /// timesheets to projects).
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> InsertSql = new Dictionary<string, string>
        {
            ["clients"] =
                "INSERT INTO clients (name, appuserid, orgid) VALUES ('rls test', @UserId, @OrgId)",
            ["costcategories"] =
                "INSERT INTO costcategories (name, appuserid, orgid) VALUES ('rls test', @UserId, @OrgId)",
            ["costentries"] =
                """
                INSERT INTO costentries (entrydate, name, categoryid, amount, currencyid, appuserid, projectid, orgid)
                VALUES (now(), 'rls test', @CostCategoryId, 1.00, (SELECT min(id) FROM currencies), @UserId, @ProjectId, @OrgId)
                """,
            ["projects"] =
                """
                INSERT INTO projects (name, startdate, enddate, appuserid, clientid, orgid)
                VALUES ('rls test', now(), now(), @UserId, @ClientId, @OrgId)
                """,
            ["revenues"] =
                """
                INSERT INTO revenues (entrydate, amount, currencyid, appuserid, projectid, orgid)
                VALUES (now(), 1.00, (SELECT min(id) FROM currencies), @UserId, @ProjectId, @OrgId)
                """,
            ["timesheets"] =
                """
                INSERT INTO timesheets (name, datetimestart, appuserid, projectid, orgid)
                VALUES ('rls test', now(), @UserId, @ProjectId, @OrgId)
                """,
        };

        public static TheoryData<string> Names => [.. InsertSql.Keys.Order()];
    }
}

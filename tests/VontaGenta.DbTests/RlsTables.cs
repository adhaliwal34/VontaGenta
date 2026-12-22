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
        /// INSERT statements for one row. They take @OrgId and @UserId, and
        /// @ClientId for a client in the same org (projects has a composite FK to clients).
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> InsertSql = new Dictionary<string, string>
        {
            ["clients"] =
                "INSERT INTO clients (name, appuserid, orgid) VALUES ('rls test', @UserId, @OrgId)",
            ["costcategories"] =
                "INSERT INTO costcategories (name, appuserid, orgid) VALUES ('rls test', @UserId, @OrgId)",
            ["projects"] =
                """
                INSERT INTO projects (name, startdate, enddate, appuserid, clientid, orgid)
                VALUES ('rls test', now(), now(), @UserId, @ClientId, @OrgId)
                """,
        };

        public static TheoryData<string> Names => [.. InsertSql.Keys.Order()];
    }
}

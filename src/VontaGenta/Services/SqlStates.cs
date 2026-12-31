namespace VontaGenta.Services
{
    /// <summary>
    /// The SQLSTATE codes of the database errors that services expect. Compare them with
    /// <see cref="System.Data.Common.DbException.SqlState"/>, so that services don't depend on Npgsql.
    /// </summary>
    public static class SqlStates
    {
        public const string RestrictViolation = "23001";
        public const string ForeignKeyViolation = "23503";
        public const string UniqueViolation = "23505";
    }
}

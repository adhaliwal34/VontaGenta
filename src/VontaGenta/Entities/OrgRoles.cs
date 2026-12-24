namespace VontaGenta.Entities
{
    /// <summary>
    /// Roles a member can hold in one org, stored in userorgroles. These aren't ASP.NET Identity roles, which are
    /// site-wide. The org's admin isn't one of them: that's <see cref="Org.AdminUserID"/>.
    /// The table's check constraint must allow every value here.
    /// </summary>
    public static class OrgRoles
    {
        public const string Finance = "finance";
    }
}

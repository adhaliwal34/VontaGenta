namespace VontaGenta.Filters
{
    /// <summary>
    /// Lets an action run without an active org on a controller that has <see cref="RequireActiveOrgAttribute"/>.
    /// <c>CurrentUser</c> is still set, but <c>ActiveOrg</c> isn't.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, Inherited = true, AllowMultiple = false)]
    public sealed class AllowNoActiveOrgAttribute : Attribute
    {
    }
}

namespace VontaGenta.Filters
{
    /// <summary>
    /// Lets an action run without an active org on a controller that has <see cref="RequireActiveOrgAttribute"/>.
    /// The action must load the user itself, because <c>CurrentUser</c> and <c>ActiveOrg</c> aren't set.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, Inherited = true, AllowMultiple = false)]
    public sealed class AllowNoActiveOrgAttribute : Attribute
    {
    }
}

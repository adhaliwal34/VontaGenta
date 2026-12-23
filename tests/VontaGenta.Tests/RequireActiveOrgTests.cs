using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using VontaGenta.Controllers;
using VontaGenta.Filters;

namespace VontaGenta.Tests
{
    /// <summary>
    /// Every controller action must be covered by [RequireActiveOrg], apart from the actions listed here.
    /// A new action is covered automatically when its controller has the filter. If a new action must
    /// work without an active org, give it [AllowNoActiveOrg] and add it to the allow-list.
    /// </summary>
    public class RequireActiveOrgTests
    {
        private static readonly HashSet<string> AllowList =
        [
            // Not a BaseController. Public pages and the error page.
            "HomeController.Index()",
            "HomeController.Privacy()",
            "HomeController.Error()",

            // Where users without an active org are sent, so they can set one, create an org, or accept or decline an invite.
            "OrgsController.Index(CancellationToken, Int32)",
            "OrgsController.SetActiveOrg(Int32, CancellationToken)",
            "OrgsController.Details(Int32?, CancellationToken)",
            "OrgsController.Create()",
            "OrgsController.Create(OrgFormViewModel, CancellationToken)",
            "OrgsController.AcceptInvite(Int32, CancellationToken)",
            "OrgsController.DeleteInviteConfirmation(Int32, CancellationToken)",
            "OrgsController.DeleteInvite(Int32, CancellationToken)",
        ];

        [Fact]
        public void EveryActionIsCoveredByRequireActiveOrgOrIsAllowListed()
        {
            var notAllowed = UncoveredActions().Except(AllowList).Order().ToList();

            Assert.True(notAllowed.Count == 0,
                "These actions aren't covered by [RequireActiveOrg]. Put the filter on the controller, or add the action to the allow-list:\n"
                + string.Join("\n", notAllowed));
        }

        [Fact]
        public void AllowListHasNoStaleEntries()
        {
            var stale = AllowList.Except(UncoveredActions()).Order().ToList();

            Assert.True(stale.Count == 0,
                "These allow-list entries are covered by [RequireActiveOrg] or no longer exist. Remove them:\n"
                + string.Join("\n", stale));
        }

        [Fact]
        public void ControllersWithRequireActiveOrgDeriveFromBaseController()
        {
            var wrongBase = ControllerTypes()
                .Where(t => t.GetCustomAttribute<RequireActiveOrgAttribute>() != null)
                .Where(t => !typeof(BaseController).IsAssignableFrom(t))
                .Select(t => t.Name)
                .ToList();

            Assert.Empty(wrongBase);
        }

        [Fact]
        public void TestFindsControllerActions()
        {
            // Guards against the discovery below silently finding nothing.
            Assert.Contains("ClientsController.Create(ClientFormViewModel, CancellationToken)",
                ControllerTypes().SelectMany(t => Actions(t).Select(m => ActionName(t, m))));
        }

        private static IEnumerable<string> UncoveredActions()
        {
            foreach (var type in ControllerTypes())
            {
                var controllerHasFilter = type.GetCustomAttribute<RequireActiveOrgAttribute>() != null;

                foreach (var method in Actions(type))
                {
                    if (!controllerHasFilter || method.GetCustomAttribute<AllowNoActiveOrgAttribute>() != null)
                    {
                        yield return ActionName(type, method);
                    }
                }
            }
        }

        private static IEnumerable<Type> ControllerTypes() =>
            typeof(BaseController).Assembly.GetTypes()
                .Where(t => t.IsClass && t.IsPublic && !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t));

        // Follows MVC's rules for which methods are actions: public instance methods that aren't
        // property accessors or [NonAction], excluding those declared by the framework base classes.
        private static IEnumerable<MethodInfo> Actions(Type controllerType) =>
            controllerType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => !m.IsSpecialName)
                .Where(m => m.DeclaringType != typeof(object)
                    && m.DeclaringType != typeof(ControllerBase)
                    && m.DeclaringType != typeof(Controller))
                .Where(m => m.GetCustomAttribute<NonActionAttribute>() == null);

        private static string ActionName(Type controllerType, MethodInfo method) =>
            $"{controllerType.Name}.{method.Name}({string.Join(", ", method.GetParameters().Select(p => TypeName(p.ParameterType)))})";

        private static string TypeName(Type type) =>
            Nullable.GetUnderlyingType(type) is { } underlying ? underlying.Name + "?" : type.Name;
    }
}

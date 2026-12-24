using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using VontaGenta.Controllers;
using VontaGenta.ViewHelpers;

namespace VontaGenta.Filters
{
    /// <summary>
    /// Only lets finance members and the admin of the active org use the controller. Anyone else is sent to
    /// the orgs page with an error. The controller needs <see cref="RequireActiveOrgAttribute"/> too, which
    /// sets <see cref="BaseController.HasFinanceAccess"/>.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public sealed class RequireFinanceAttribute : Attribute, IAsyncActionFilter, IOrderedFilter
    {
        // Filters run in ascending order, and [RequireActiveOrg] has the default of 0, so this runs after it.
        public int Order => 1;

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            if (context.Controller is not BaseController controller)
            {
                throw new InvalidOperationException(
                    $"[RequireFinance] can only be used on controllers that derive from {nameof(BaseController)}.");
            }

            if (!controller.HasFinanceAccess)
            {
                controller.TempData.AddErrorMessage("Error: Action not allowed");
                context.Result = new RedirectToActionResult("Index", "Orgs", null);
                return;
            }

            await next();
        }
    }
}

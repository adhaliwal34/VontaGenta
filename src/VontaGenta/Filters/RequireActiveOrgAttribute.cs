using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using VontaGenta.Controllers;
using VontaGenta.Data;
using VontaGenta.Services;

namespace VontaGenta.Filters
{
    /// <summary>
    /// Loads the logged-in user and their active org before each action of the controller runs, and
    /// redirects to Orgs/Index?error=1 when the user has no active org. The action reads them from
    /// <see cref="BaseController.CurrentUser"/> and <see cref="BaseController.ActiveOrg"/>.
    /// Actions that must work without an active org opt out with <see cref="AllowNoActiveOrgAttribute"/>.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public sealed class RequireActiveOrgAttribute : Attribute, IAsyncActionFilter
    {
        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            if (context.ActionDescriptor.EndpointMetadata.OfType<AllowNoActiveOrgAttribute>().Any())
            {
                await next();
                return;
            }

            if (context.Controller is not BaseController controller)
            {
                throw new InvalidOperationException(
                    $"[RequireActiveOrg] can only be used on controllers that derive from {nameof(BaseController)}.");
            }

            var httpContext = context.HttpContext;
            var appUserRepo = httpContext.RequestServices.GetRequiredService<IAppUserRepo>();
            var userOrgsService = httpContext.RequestServices.GetRequiredService<IUserOrgsService>();

            // Loads the user's time zone too, which the Revenues and Timesheets pages need.
            // A database error isn't caught here or in GetActiveOrg. No page can do anything useful without
            // the user, so they get the error page and ASP.NET Core logs the exception.
            var user = await appUserRepo.GetAppUserAndRelatedFields(httpContext.User.Identity?.Name, httpContext.RequestAborted)
                ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrgDto = await userOrgsService.GetActiveOrg(user.Id, httpContext.RequestAborted);

            if (!activeOrgDto.IsSuccess)
            {
                context.Result = new RedirectToActionResult("Index", "Orgs", new { error = 1 });
                return;
            }

            // The layout shows the active org's name.
            controller.ViewData["OrgName"] = activeOrgDto.Org.Name;
            controller.CurrentUser = user;
            controller.ActiveOrg = activeOrgDto.Org;
            controller.HasFinanceAccess = await userOrgsService.HasFinanceAccess(user.Id, activeOrgDto.Org.ID, httpContext.RequestAborted);
            // The layout hides the Revenues link from users who can't use it.
            controller.ViewData["HasFinanceAccess"] = controller.HasFinanceAccess;

            await next();
        }
    }
}

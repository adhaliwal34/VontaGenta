using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using VontaGenta.Controllers;
using VontaGenta.Services;

namespace VontaGenta.Filters
{
    /// <summary>
    /// Loads the logged-in user's active org before each action of the controller runs, and redirects to
    /// Orgs/Index?error=1 when they don't have one. The action reads it from <see cref="BaseController.ActiveOrg"/>.
    /// <see cref="LoadCurrentUserAttribute"/> has already loaded the user.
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
            var userOrgsService = httpContext.RequestServices.GetRequiredService<IUserOrgsService>();

            var userId = controller.CurrentUser.Id;

            // A database error isn't caught here or in GetActiveOrg, so the user gets the error page and
            // ASP.NET Core logs the exception.
            var activeOrgDto = await userOrgsService.GetActiveOrg(userId, httpContext.RequestAborted);

            if (!activeOrgDto.IsSuccess)
            {
                context.Result = new RedirectToActionResult("Index", "Orgs", new { error = 1 });
                return;
            }

            // The layout shows the active org's name.
            controller.ViewData["OrgName"] = activeOrgDto.Org.Name;
            controller.ActiveOrg = activeOrgDto.Org;
            controller.HasFinanceAccess = await userOrgsService.HasFinanceAccess(userId, activeOrgDto.Org.ID, httpContext.RequestAborted);
            // The layout hides the Revenues link from users who can't use it.
            controller.ViewData["HasFinanceAccess"] = controller.HasFinanceAccess;

            await next();
        }
    }
}

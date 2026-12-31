using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.Filters;
using VontaGenta.Controllers;
using VontaGenta.Services;

namespace VontaGenta.Filters
{
    /// <summary>
    /// Loads the logged-in user before each action runs. The action reads them from
    /// <see cref="BaseController.CurrentUser"/>. It's on <see cref="BaseController"/>, so every
    /// controller that derives from it has it.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public sealed class LoadCurrentUserAttribute : Attribute, IAsyncActionFilter, IOrderedFilter
    {
        // Filters run in ascending order, and [RequireActiveOrg] has the default of 0, so this runs before it.
        public int Order => -1;

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            if (context.Controller is not BaseController controller)
            {
                throw new InvalidOperationException(
                    $"[LoadCurrentUser] can only be used on controllers that derive from {nameof(BaseController)}.");
            }

            var httpContext = context.HttpContext;

            // [Authorize] has already refused anyone who must log in, so this action is open to visitors.
            if (httpContext.User.Identity?.IsAuthenticated != true)
            {
                await next();
                return;
            }

            var userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? throw new InvalidOperationException("The login cookie has no user ID");

            var usersService = httpContext.RequestServices.GetRequiredService<IApplicationUsersService>();

            // Loads the user's time zone too, which the Revenues and Timesheets pages need.
            var userDto = await usersService.GetAppUserAndRelatedFields(userId, httpContext.RequestAborted);

            if (!userDto.IsSuccess)
            {
                throw new InvalidOperationException("Logged in user not found");
            }

            controller.CurrentUser = userDto.User;

            await next();
        }
    }
}

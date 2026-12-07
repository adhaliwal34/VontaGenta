using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using VontaGenta.Entities;
using VontaGenta.Models;
using VontaGenta.Services;
using VontaGenta.ViewHelpers;

namespace VontaGenta.Controllers
{
    public class BaseController : Controller
    {

        private readonly IUserOrgsService _userOrgsService;

        protected BaseController(IUserOrgsService userOrgsService)
        {
            _userOrgsService = userOrgsService;
        }

        protected void SetStatus(string message)
        {
            TempData["StatusMessage"] = message;
        }

        protected string? GetStatus()
        {
            return (string?)TempData["StatusMessage"];
        }

        protected bool HasStatusMessage()
        {
            return (string?)TempData.Peek("StatusMessage") != null;
        }

        protected void SetError(string message)
        {
            TempData["ErrorMessage"] = message;
        }

        protected string? GetError()
        {
            return (string?)TempData["ErrorMessage"];
        }

        protected bool HasErrorMessage()
        {
            return (string?)TempData.Peek("ErrorMessage") != null;
        }

        protected float GetSystemVersion(IConfiguration config)
        {
            float sysVerFloat = 0f;
            var sysVer = config["SystemVersion"];

            if (string.IsNullOrEmpty(sysVer))
            {
                return sysVerFloat;
            }

            try
            {
                sysVerFloat = float.Parse(sysVer, CultureInfo.InvariantCulture);
            }
            catch
            {
                // TODO log error
            }

            return sysVerFloat;
        }

        protected async Task<Org?> GetActiveOrgSetName(string userId, CancellationToken ct)
        {
            var activeOrgDto = await _userOrgsService.GetActiveOrg(userId, ct);

            if (activeOrgDto.IsSuccess)
            {
                ViewData["OrgName"] = activeOrgDto.Org.Name;
                return activeOrgDto.Org;
            }

            return null;
        }

        #region Select List Helpers

        public bool SetCategoriesSelectList(IHasCategoriesSelectLists vm)
        {
            var selectListHelpers = new SelectListHelpers();

            var error = selectListHelpers.SetCategoriesSelectList(vm);

            if (!string.IsNullOrEmpty(error))
            {
                SetError(error);
                return false;
            }

            return true;
        }

        public bool SetProjectSelectList(IHasProjectsSelectLists vm)
        {
            var selectListHelpers = new SelectListHelpers();

            var error = selectListHelpers.SetProjectSelectList(vm);

            if (!string.IsNullOrEmpty(error))
            {
                SetError(error);
                return false;
            }

            return true;
        }

        public bool SetCurrencySelectList(IHasCurrenciesSelectLists vm)
        {
            var selectListHelpers = new SelectListHelpers();

            var error = selectListHelpers.SetCurrenciesSelectList(vm);

            if (!string.IsNullOrEmpty(error))
            {
                SetError(error);
                return false;
            }

            return true;
        }

        public bool SetClientSelectList(IHasClientsSelectLists vm)
        {
            var selectListHelpers = new SelectListHelpers();

            var error = selectListHelpers.SetClientSelectList(vm);

            if (!string.IsNullOrEmpty(error))
            {
                SetError(error);
                return false;
            }

            return true;
        }

        #endregion

        // Load the logged-in user from the db. If the cookie is valid but the user has been
        // removed, sign them out and return null. The caller should then return Challenge().
        protected async Task<ApplicationUser?> GetCurrentUserOrSignOut(
            ICurrentUser currentUser,
            IApplicationUsersService applicationUsersService,
            CancellationToken ct)
        {
            var userId = currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var user = await applicationUsersService.GetAppUserAndRelatedFields(userId, ct);

            if (user == null)
            {
                await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            }

            return user;
        }
    }
}

using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using VontaGenta.Entities;
using VontaGenta.Models;
using VontaGenta.Services;
using VontaGenta.ViewHelpers;

namespace VontaGenta.Controllers
{
    public abstract class BaseController : Controller
    {
        // Only for controllers that still call GetActiveOrgSetName. Removed once they all use [RequireActiveOrg].
        private readonly IUserOrgsService? _userOrgsService;

        protected BaseController()
        {
        }

        protected BaseController(IUserOrgsService userOrgsService)
        {
            _userOrgsService = userOrgsService;
        }

        /// <summary>
        /// The logged-in user, with their time zone. Set by <see cref="Filters.RequireActiveOrgAttribute"/>.
        /// </summary>
        protected internal AppUser CurrentUser
        {
            get => field ?? throw new InvalidOperationException(NotSetByFilterMessage(nameof(CurrentUser)));
            set => field = value;
        }

        /// <summary>
        /// The logged-in user's active org. Set by <see cref="Filters.RequireActiveOrgAttribute"/>.
        /// </summary>
        protected internal Org ActiveOrg
        {
            get => field ?? throw new InvalidOperationException(NotSetByFilterMessage(nameof(ActiveOrg)));
            set => field = value;
        }

        private string NotSetByFilterMessage(string propertyName) =>
            $"{propertyName} isn't set. {GetType().Name} needs [RequireActiveOrg], and the action mustn't have [AllowNoActiveOrg].";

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
            var userOrgsService = _userOrgsService
                ?? throw new InvalidOperationException($"{GetType().Name} must pass IUserOrgsService to the BaseController constructor.");

            var activeOrgDto = await userOrgsService.GetActiveOrg(userId, ct);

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

    }
}

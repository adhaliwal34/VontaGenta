using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VontaGenta.Services;

namespace VontaGenta.Controllers
{

    [Authorize(Roles = "Administrator")]
    public class AdminController : BaseController
    {
        private readonly ICurrentUser _currentUser;

        public AdminController(IUserOrgsService userOrgsService, ICurrentUser currentUser)
        : base(userOrgsService)
        {
            _currentUser = currentUser;
        }

        // Currently this controller has no purpose
        public async Task<IActionResult> Index(CancellationToken ct)
        {

            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            return View();
        }
    }
}

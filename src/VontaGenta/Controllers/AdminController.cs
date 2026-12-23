using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VontaGenta.Filters;

namespace VontaGenta.Controllers
{

    [Authorize(Roles = "Administrator")]
    [RequireActiveOrg]
    public class AdminController : BaseController
    {
        // Currently this controller has no purpose
        public IActionResult Index()
        {
            return View();
        }
    }
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Filters;
using VontaGenta.Mapping;
using VontaGenta.Models;
using VontaGenta.Services;

namespace VontaGenta.Controllers
{
    [Authorize]
    [RequireActiveOrg]
    public class OrgsController : BaseController
    {
        private readonly IOrgsService _orgsService;
        private readonly IAppUserRepo _appUserRepo;
        private readonly IOrgInvitesService _orgInvitesService;
        private readonly IUserOrgsService _userOrgsService;

        public OrgsController(IOrgsService orgsService,
            IUserOrgsService userOrgsService,
            IAppUserRepo appUserRepo,
            IOrgInvitesService orgInvitesService)
        {
            _orgsService = orgsService;
            _userOrgsService = userOrgsService;
            _appUserRepo = appUserRepo;
            _orgInvitesService = orgInvitesService;
        }

        // GET: Orgs
        [AllowNoActiveOrg]
        public async Task<IActionResult> Index(CancellationToken ct, int error = 0)
        {
            var user = await _appUserRepo.GetAppUser(HttpContext.User) ?? throw new InvalidOperationException("Logged in user not found");

            var dto = await _orgsService.GetOrgs(user.Id, ct);

            var vm = new OrgIndexViewModel();

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return View(vm);
            }

            var orgInvitesDto = await _orgInvitesService.GetAllInvitesToUser(user.Id, ct);

            if (orgInvitesDto.IsSuccess)
            {
                vm.OrgInvites = orgInvitesDto.OrgInvites;
            }
            else
            {
                SetError(orgInvitesDto.AppError);
                // Continue execution. Not necessary to stop display of page.
            }

            foreach (var item in dto.List.Where(t => t.IsAdmin(user.Id)).ToList())
            {
                vm.OrgsOwned.Add(item.ToDetailsViewModel());
            }

            foreach (var item in dto.List.Where(t => !t.IsAdmin(user.Id)).ToList())
            {
                vm.OrgsJoined.Add(item.ToDetailsViewModel());
            }

            if (!dto.ListHasActiveOrg)
            {
                SetStatus("An Organisation must be set as active before proceeding");
            }

            if (error == 1)
            {
                SetError("Active org not found.");
            }

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AllowNoActiveOrg]
        public async Task<IActionResult> SetActiveOrg(int id, CancellationToken ct)
        {
            var user = await _appUserRepo.GetAppUser(HttpContext.User) ?? throw new InvalidOperationException("Logged in user not found");

            var dto = await _userOrgsService.SetActiveOrg(user.Id, id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            SetStatus(dto.Status);

            return RedirectToAction(nameof(Index));
        }

        // GET: Orgs/Details/5
        [AllowNoActiveOrg]
        public async Task<IActionResult> Details(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var user = await _appUserRepo.GetAppUser(HttpContext.User) ?? throw new InvalidOperationException("Logged in user not found");

            var dto = await _orgsService.GetOrgAndRelatedFields(id.Value, user.Id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            var vm = new OrgDetailsViewModel();

            dto.Org.MapTo(vm);

            var orgMembersDto = await _userOrgsService.GetUsersInOrg(dto.Org.ID, ct);

            if (orgMembersDto.IsSuccess)
            {
                vm.OrgMembers = orgMembersDto.List.Select(u => u.User.Name).ToList();
            }
            else
            {
                SetError(orgMembersDto.AppError);
            }

            vm.ShowEditLink = dto.Org.IsAdmin(user.Id);

            return View(vm);
        }

        // GET: Orgs/Create
        [AllowNoActiveOrg]
        public IActionResult Create()
        {
            return View(new OrgFormViewModel());
        }

        // POST: Orgs/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [AllowNoActiveOrg]
        public async Task<IActionResult> Create(OrgFormViewModel vm, CancellationToken ct)
        {
            if (ModelState.IsValid)
            {
                var user = await _appUserRepo.GetAppUser(HttpContext.User) ?? throw new InvalidOperationException("Logged in user not found");

                var org = new Org();

                vm.MapTo(org);

                org.AppUserID = user.Id;

                var dto = await _orgsService.SaveOrg(org, user.Id, ct);

                if (!dto.IsSuccess)
                {
                    SetError(dto.AppError);
                    return View(vm);
                }

                SetStatus(dto.Status);
                return RedirectToAction(nameof(Index));
            }

            return View(vm);
        }

        // GET: Orgs/Edit/5
        public async Task<IActionResult> Edit(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var dto = await _orgsService.GetOrgAsAdmin(id.Value, CurrentUser.Id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            var vm = new OrgEditViewModel();

            dto.Org.MapTo(vm);

            return View(vm);
        }

        // POST: Orgs/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, OrgEditViewModel vm, CancellationToken ct)
        {
            if (!ModelState.IsValid)
            {
                // UserName is display only and is not posted back, so load it again for the page heading.
                var orgDto = await _orgsService.GetOrgAsAdmin(id, CurrentUser.Id, ct);

                if (!orgDto.IsSuccess)
                {
                    SetError(orgDto.AppError);
                    return RedirectToAction(nameof(Index));
                }

                vm.UserName = orgDto.Org.User.Name;

                return View(vm);
            }

            var editedOrg = new Org { ID = id };

            vm.MapTo(editedOrg);

            var dto = await _orgsService.UpdateOrg(editedOrg, CurrentUser.Id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
            }

            SetStatus(dto.Status);

            return RedirectToAction(nameof(Index));
        }

        // GET: Orgs/Delete/5
        public async Task<IActionResult> Delete(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var dto = await _orgsService.GetOrgAsAdmin(id.Value, CurrentUser.Id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            var vm = new OrgDetailsViewModel();

            dto.Org.MapTo(vm);

            return View(vm);
        }

        // POST: Orgs/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id, CancellationToken ct)
        {
            var dto = await _orgsService.DeleteOrg(id, CurrentUser.Id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
            }

            SetStatus(dto.Status);

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> AddInvites(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var dto = await _orgsService.GetOrgAsAdmin(id.Value, CurrentUser.Id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            var vm = new OrgAddInviteViewModel();

            dto.Org.MapTo(vm);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddInvites(int id, string emailsToInvite, CancellationToken ct)
        {
            var dto = await _orgInvitesService.AddOrgInvites(id, CurrentUser.Id, emailsToInvite, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
            }
            else
            {
                SetStatus(dto.Status);
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AllowNoActiveOrg]
        public async Task<IActionResult> AcceptInvite(int id, CancellationToken ct)
        {
            var user = await _appUserRepo.GetAppUser(HttpContext.User) ?? throw new InvalidOperationException("Logged in user not found");

            var dto = await _orgInvitesService.AcceptOrgInvite(id, user.Id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
            }
            else
            {
                SetStatus(dto.Status);
            }

            return RedirectToAction(nameof(Index));
        }

        [AllowNoActiveOrg]
        public async Task<IActionResult> DeleteInviteConfirmation(int id, CancellationToken ct)
        {
            var user = await _appUserRepo.GetAppUser(HttpContext.User) ?? throw new InvalidOperationException("Logged in user not found");

            var dto = await _orgInvitesService.GetOrgInviteToUser(id, user.Id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            var vm = new OrgInviteDeleteConfirmationViewModel();

            dto.OrgInvite.MapTo(vm);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AllowNoActiveOrg]
        public async Task<IActionResult> DeleteInvite(int id, CancellationToken ct)
        {
            var user = await _appUserRepo.GetAppUser(HttpContext.User) ?? throw new InvalidOperationException("Logged in user not found");

            var dto = await _orgInvitesService.DeleteOrgInvite(id, user.Id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
            }
            else
            {
                SetStatus(dto.Status);
            }

            return RedirectToAction(nameof(Index));
        }

        // GET: Orgs/ChangeAdmin/5
        public async Task<IActionResult> ChangeAdmin(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            return await ChangeAdminView(id.Value, new OrgChangeAdminViewModel(), ct);
        }

        // POST: Orgs/ChangeAdmin/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangeAdmin(int id, OrgChangeAdminViewModel vm, CancellationToken ct)
        {
            if (!ModelState.IsValid)
            {
                return await ChangeAdminView(id, vm, ct);
            }

            var dto = await _orgsService.ChangeAdmin(id, vm.NewAdminUserID, CurrentUser.Id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
            }
            else
            {
                SetStatus(dto.Status);
            }

            return RedirectToAction(nameof(Index));
        }

        // Shows the form with the org's name and its other members, or redirects if the user can't change the admin.
        private async Task<IActionResult> ChangeAdminView(int id, OrgChangeAdminViewModel vm, CancellationToken ct)
        {
            var dto = await _orgsService.GetOrgAsAdmin(id, CurrentUser.Id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            var membersDto = await _userOrgsService.GetUsersInOrg(id, ct);

            if (!membersDto.IsSuccess)
            {
                SetError(membersDto.AppError);
                return RedirectToAction(nameof(Index));
            }

            vm.ID = dto.Org.ID;
            vm.Name = dto.Org.Name;
            // Two members can have the same name, so show the email too.
            vm.Members = membersDto.List
                .Where(m => !dto.Org.IsAdmin(m.AppUserID))
                .OrderBy(m => m.User.Name)
                .Select(m => new SelectListItem($"{m.User.Name} ({m.User.Email})", m.AppUserID))
                .ToList();

            return View(nameof(ChangeAdmin), vm);
        }

        // GET: Orgs/FinanceMembers/5
        public async Task<IActionResult> FinanceMembers(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var dto = await _orgsService.GetFinanceMembers(id.Value, CurrentUser.Id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            return View(dto.ToViewModel());
        }

        // POST: Orgs/AddFinanceMember/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> AddFinanceMember(int id, string memberUserId, CancellationToken ct) =>
            SetFinanceRole(id, memberUserId, hasRole: true, ct);

        // POST: Orgs/RemoveFinanceMember/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> RemoveFinanceMember(int id, string memberUserId, CancellationToken ct) =>
            SetFinanceRole(id, memberUserId, hasRole: false, ct);

        private async Task<IActionResult> SetFinanceRole(int id, string memberUserId, bool hasRole, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(memberUserId))
            {
                return NotFound();
            }

            var dto = await _orgsService.SetFinanceRole(id, memberUserId, hasRole, CurrentUser.Id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            SetStatus(dto.Status);

            return RedirectToAction(nameof(FinanceMembers), new { id });
        }

        // GET: Orgs/Leave/5
        public async Task<IActionResult> Leave(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var dto = await _orgsService.GetOrgAndRelatedFields(id.Value, CurrentUser.Id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            if (dto.Org.IsAdmin(CurrentUser.Id))
            {
                SetError(LeaveOrgDTO.AdminCannotLeave);
                return RedirectToAction(nameof(Index));
            }

            var vm = new OrgDetailsViewModel();

            dto.Org.MapTo(vm);

            return View(vm);
        }

        // POST: Orgs/Leave/5
        [HttpPost, ActionName("Leave")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LeaveConfirmed(int id, CancellationToken ct)
        {
            var dto = await _userOrgsService.LeaveOrg(CurrentUser.Id, id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
            }
            else
            {
                SetStatus(dto.Status);
            }

            return RedirectToAction(nameof(Index));
        }
    }
}

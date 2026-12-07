using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VontaGenta.Entities;
using VontaGenta.Mapping;
using VontaGenta.Models;
using VontaGenta.Services;

namespace VontaGenta.Controllers
{
    [Authorize]
    public class CostCategoriesController : BaseController
    {
        private readonly ICurrentUser _currentUser;
        private readonly ICostCategoriesService _costCategoriesService;

        public CostCategoriesController(ICurrentUser currentUser,
            ICostCategoriesService costCategoriesService,
            IUserOrgsService userOrgsService) : base(userOrgsService)
        {
            _currentUser = currentUser;
            _costCategoriesService = costCategoriesService;
        }

        // GET: CostCategories
        public async Task<IActionResult> Index(CancellationToken ct)
        {
            // This action is often redirected to with status messages and should maintain that data.
            var existingStatus = GetStatus();

            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            var dto = await _costCategoriesService.GetCategoriesForMemberOrg(userId, activeOrg.ID, ct);

            if (!dto.IsSuccess)
            {
                SetError($"{dto.AppError}");
            }

            if (existingStatus != null || dto.Status != null)
            {
                SetStatus($"{existingStatus} {dto.Status}");
                // Don't redirect from here. No sensible place to redirect to.
            }

            var vm = new CostCategoryIndexViewModel();

            // TODO: get org
            // TODO: check that user is the org owner or member
            // TODO: check authorisation based on owner or member status
            // Currently it's true because only the owner can get here.
            vm.CanCreate = vm.CanEditOrDelete = true;

            foreach (var item in dto.List)
            {
                vm.List.Add(item.ToDetailsViewModel());
            }

            return View(vm);
        }

        // GET: CostCategories/Details/5
        public async Task<IActionResult> Details(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            var dto = await _costCategoriesService.GetCategory(id.Value, userId, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            var vm = new CostCategoryDetailsViewModel();

            dto.Category.MapTo(vm);

            return View(vm);
        }

        // GET: CostCategories/Create
        public async Task<IActionResult> Create(CancellationToken ct)
        {
            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            var vm = new CostCategoryFormViewModel();

            return View(vm);
        }

        // POST: CostCategories/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CostCategoryFormViewModel vm, CancellationToken ct)
        {
            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            if (!ModelState.IsValid)
            {
                return View(vm);
            }

            var category = new Category();

            vm.MapTo(category);

            category.AppUserID = userId;
            category.OrgID = activeOrg.ID;

            var dto = await _costCategoriesService.SaveCategory(category, userId, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
            }

            return RedirectToAction(nameof(Index));
        }

        // GET: CostCategories/Edit/5
        public async Task<IActionResult> Edit(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            var dto = await _costCategoriesService.GetCategory(id.Value, userId, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            var vm = new CostCategoryFormViewModel();

            dto.Category.MapTo(vm);

            return View(vm);
        }

        // POST: CostCategories/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, CostCategoryFormViewModel vm, CancellationToken ct)
        {
            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            if (!ModelState.IsValid)
            {
                return View(vm);
            }

            var editedCategory = new Category { ID = id };

            vm.MapTo(editedCategory);

            editedCategory.AppUserID = userId;

            var dto = await _costCategoriesService.UpdateCategory(editedCategory, userId, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
            }

            return RedirectToAction(nameof(Index));
        }

        // GET: CostCategories/Delete/5
        public async Task<IActionResult> Delete(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            var dto = await _costCategoriesService.GetCategory(id.Value, userId, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            var vm = new CostCategoryDetailsViewModel();

            dto.Category.MapTo(vm);

            return View(vm);
        }

        // POST: CostCategories/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            var dto = await _costCategoriesService.DeleteCategory(id.Value, userId, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
            }

            return RedirectToAction(nameof(Index));
        }

    }
}

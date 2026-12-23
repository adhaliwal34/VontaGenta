using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VontaGenta.Entities;
using VontaGenta.Filters;
using VontaGenta.Mapping;
using VontaGenta.Models;
using VontaGenta.Services;

namespace VontaGenta.Controllers
{
    [Authorize]
    [RequireActiveOrg]
    public class CostCategoriesController : BaseController
    {
        private readonly ICostCategoriesService _costCategoriesService;

        public CostCategoriesController(ICostCategoriesService costCategoriesService)
        {
            _costCategoriesService = costCategoriesService;
        }

        // GET: CostCategories
        public async Task<IActionResult> Index(CancellationToken ct)
        {
            // This action is often redirected to with status messages and should maintain that data.
            var existingStatus = GetStatus();

            var dto = await _costCategoriesService.GetCategoriesForOrg(ActiveOrg.ID, ct);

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

            // Any org member can create, edit and delete cost categories for now.
            // TODO: #31 limit this to the org admin.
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

            var dto = await _costCategoriesService.GetCategory(ActiveOrg.ID, id.Value, ct);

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
        public IActionResult Create()
        {
            var vm = new CostCategoryFormViewModel();

            return View(vm);
        }

        // POST: CostCategories/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CostCategoryFormViewModel vm, CancellationToken ct)
        {
            if (!ModelState.IsValid)
            {
                return View(vm);
            }

            var category = new Category();

            vm.MapTo(category);

            category.AppUserID = CurrentUser.Id;
            category.OrgID = ActiveOrg.ID;

            var dto = await _costCategoriesService.SaveCategory(ActiveOrg.ID, category, CurrentUser.Id, ct);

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

        // GET: CostCategories/Edit/5
        public async Task<IActionResult> Edit(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var dto = await _costCategoriesService.GetCategory(ActiveOrg.ID, id.Value, ct);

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
            if (!ModelState.IsValid)
            {
                return View(vm);
            }

            var editedCategory = new Category { ID = id };

            vm.MapTo(editedCategory);

            editedCategory.AppUserID = CurrentUser.Id;

            var dto = await _costCategoriesService.UpdateCategory(ActiveOrg.ID, editedCategory, ct);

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

        // GET: CostCategories/Delete/5
        public async Task<IActionResult> Delete(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var dto = await _costCategoriesService.GetCategory(ActiveOrg.ID, id.Value, ct);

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

            var dto = await _costCategoriesService.DeleteCategory(ActiveOrg.ID, id.Value, ct);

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

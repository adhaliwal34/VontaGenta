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

        // Any member of the org can view its cost categories, but only its admin can change them.
        // The service checks this too, inside the transaction.
        private bool IsOrgAdmin => ActiveOrg.IsAdmin(CurrentUser.Id);

        // GET: CostCategories
        public async Task<IActionResult> Index(CancellationToken ct)
        {
            var dto = await _costCategoriesService.GetCategoriesForOrg(ActiveOrg.ID, ct);

            if (!dto.IsSuccess)
            {
                SetError($"{dto.AppError}");
            }

            var vm = new CostCategoryIndexViewModel();

            vm.CanCreate = vm.CanEditOrDelete = IsOrgAdmin;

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
            vm.CanEdit = IsOrgAdmin;

            return View(vm);
        }

        // GET: CostCategories/Create
        public IActionResult Create()
        {
            if (!IsOrgAdmin)
            {
                return ActionNotAllowed();
            }

            var vm = new CostCategoryFormViewModel();

            return View(vm);
        }

        // POST: CostCategories/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CostCategoryFormViewModel vm, CancellationToken ct)
        {
            if (!IsOrgAdmin)
            {
                return ActionNotAllowed();
            }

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
                return View(vm);
            }

            SetStatus(dto.Status);

            return RedirectToAction(nameof(Index));
        }

        // GET: CostCategories/Edit/5
        public async Task<IActionResult> Edit(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            if (!IsOrgAdmin)
            {
                return ActionNotAllowed();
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
            if (!IsOrgAdmin)
            {
                return ActionNotAllowed();
            }

            if (!ModelState.IsValid)
            {
                return View(vm);
            }

            var editedCategory = new Category { ID = id };

            vm.MapTo(editedCategory);

            editedCategory.AppUserID = CurrentUser.Id;

            var dto = await _costCategoriesService.UpdateCategory(ActiveOrg.ID, editedCategory, CurrentUser.Id, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return View(vm);
            }

            SetStatus(dto.Status);

            return RedirectToAction(nameof(Index));
        }

        // GET: CostCategories/Delete/5
        public async Task<IActionResult> Delete(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            if (!IsOrgAdmin)
            {
                return ActionNotAllowed();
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

            if (!IsOrgAdmin)
            {
                return ActionNotAllowed();
            }

            var dto = await _costCategoriesService.DeleteCategory(ActiveOrg.ID, id.Value, CurrentUser.Id, ct);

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

        private RedirectToActionResult ActionNotAllowed()
        {
            SetError("Error: Action not allowed");
            return RedirectToAction(nameof(Index));
        }
    }
}
